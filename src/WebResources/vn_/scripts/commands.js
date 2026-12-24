/*
 * VNEXT CRM – command bar actions (web resource vn_/scripts/commands.js)
 *
 * Buttons on the Lead and Opportunity forms and on the Opportunity Lines subgrid call these
 * functions. Each one collects input (in vn_/pages/command-dialog.html when input is needed)
 * and calls the matching Custom API (or, for Disqualify, saves one ordinary status update that
 * the PL02 guard validates). All rules are enforced on the server; the checks here only give a
 * friendlier message before the call.
 *
 * Mark as Sent (Email form) logs an email that was sent outside the app, for example from Outlook.
 */
var VN = window.VN || {};
VN.Commands = (function () {
    "use strict";

    var DIALOG = "vn_/pages/command-dialog.html";
    var LEAD_NEW = 1;
    var LEAD_CONTACTED = 127440001;
    var STAGES = [
        { value: 100000000, name: "Qualify" },
        { value: 100000001, name: "Develop" },
        { value: 100000002, name: "Propose" },
        { value: 100000003, name: "Close" }
    ];

    // ---------------------------------------------------------------- helpers
    function formFrom(arg) {
        if (arg && arg.data && arg.data.entity) return arg;
        if (arg && typeof arg.getFormContext === "function") return arg.getFormContext();
        return window.Xrm && Xrm.Page && Xrm.Page.data ? Xrm.Page : null; // fallback for older hosts
    }

    function recordId(form) {
        return form.data.entity.getId().replace(/[{}]/g, "").toLowerCase();
    }

    function alertText(text, title) {
        return Xrm.Navigation.openAlertDialog({ text: text, title: title || "VNEXT CRM" });
    }

    function ensureSaved(form) {
        if (form.ui.getFormType && form.ui.getFormType() === 1) {
            alertText("Save the record first.");
            return false;
        }
        if (form.data.entity.getIsDirty()) {
            alertText("You have unsaved changes. Save the record, then try again.");
            return false;
        }
        return true;
    }

    function value(form, name) {
        var a = form.getAttribute(name);
        return a ? a.getValue() : null;
    }

    function openDialog(mode, form, title, extra, height) {
        var data = { mode: mode, id: recordId(form) };
        for (var k in extra || {}) data[k] = extra[k];
        return Xrm.Navigation.navigateTo(
            { pageType: "webresource", webresourceName: DIALOG, data: encodeURIComponent(JSON.stringify(data)) },
            { target: 2, position: 1, width: { value: 520, unit: "px" }, height: { value: height || 560, unit: "px" }, title: title }
        ).then(function () { return form.data.refresh(false); })
         .then(function () { refreshLines(form); });
    }

    function refreshLines(form) {
        var grid = form.getControl && form.getControl("OpportunityLines");
        if (grid && grid.refresh) grid.refresh();
    }

    function callApi(entitySet, id, action, body) {
        return fetch(Xrm.Utility.getGlobalContext().getClientUrl() + "/api/data/v9.2/" + entitySet + "(" + id + ")/Microsoft.Dynamics.CRM." + action, {
            method: "POST",
            credentials: "same-origin",
            headers: { "Accept": "application/json", "Content-Type": "application/json; charset=utf-8", "OData-Version": "4.0", "OData-MaxVersion": "4.0" },
            body: JSON.stringify(body)
        }).then(function (r) {
            return r.text().then(function (t) {
                var j = t ? JSON.parse(t) : {};
                if (!r.ok) throw new Error(j.error && j.error.message ? j.error.message : "Request failed (" + r.status + ").");
                return j;
            });
        });
    }

    function rowVersion(entitySet, id) {
        return Xrm.WebApi.retrieveRecord(entitySet === "vn_opportunities" ? "vn_opportunity" : "vn_lead", id, "?$select=versionnumber")
            .then(function (r) { return String(r.versionnumber); });
    }

    // ---------------------------------------------------------------- Lead
    function qualifyLead(primaryControl) {
        var form = formFrom(primaryControl);
        if (!form || !ensureSaved(form)) return;
        if (value(form, "statuscode") !== LEAD_CONTACTED) {
            alertText("Only a Contacted Lead can be qualified. Mark the Lead as Contacted first (Status Reason in the header).");
            return;
        }
        openDialog("qualify", form, "Qualify Lead", {
            company: value(form, "vn_companyname") || "",
            need: value(form, "vn_need") || ""
        }, 600);
    }

    // BR07: an Open (New or Contacted) Lead is closed as Disqualified with a reason and comments.
    function disqualifyLead(primaryControl) {
        var form = formFrom(primaryControl);
        if (!form || !ensureSaved(form)) return;
        var status = value(form, "statuscode");
        if (status !== null && status !== LEAD_NEW && status !== LEAD_CONTACTED) {
            alertText("This Lead is already closed.");
            return;
        }
        openDialog("disqualify", form, "Disqualify Lead", null, 560);
    }

    // ---------------------------------------------------------------- Opportunity
    function openOpportunity(form) {
        if (!form || !ensureSaved(form)) return false;
        var status = value(form, "statuscode");
        if (status !== null && status !== 1) {
            alertText("This Opportunity is closed.");
            return false;
        }
        return true;
    }

    function advanceStage(primaryControl) {
        var form = formFrom(primaryControl);
        if (!openOpportunity(form)) return;
        var current = value(form, "vn_stage") || STAGES[0].value;
        var idx = STAGES.map(function (s) { return s.value; }).indexOf(current);
        if (idx < 0 || idx >= STAGES.length - 1) {
            alertText("The Opportunity is already at the Close stage. Use Mark Won or Mark Lost.");
            return;
        }
        var next = STAGES[idx + 1];
        var id = recordId(form);
        Xrm.Navigation.openConfirmDialog({
            title: "Advance stage",
            text: "Move this Opportunity from " + STAGES[idx].name + " to " + next.name + "?",
            confirmButtonLabel: "Advance"
        }).then(function (r) {
            if (!r.confirmed) return;
            Xrm.Utility.showProgressIndicator("Advancing to " + next.name + "…");
            return rowVersion("vn_opportunities", id)
                .then(function (rv) {
                    return callApi("vn_opportunities", id, "vn_TransitionOpportunity", { Command: "Advance", ExpectedRowVersion: rv, TargetStage: next.value });
                })
                .then(function () {
                    Xrm.Utility.closeProgressIndicator();
                    return form.data.refresh(false);
                })
                .catch(function (e) {
                    Xrm.Utility.closeProgressIndicator();
                    alertText(e.message, "Could not advance");
                });
        });
    }

    function markWon(primaryControl) {
        var form = formFrom(primaryControl);
        if (!openOpportunity(form)) return;
        if (value(form, "vn_stage") !== STAGES[3].value) {
            alertText("Won can only be recorded from the Close stage. Use Advance Stage first.");
            return;
        }
        openDialog("won", form, "Mark as Won", { total: value(form, "vn_total") }, 460);
    }

    function markLost(primaryControl) {
        var form = formFrom(primaryControl);
        if (!openOpportunity(form)) return;
        openDialog("lost", form, "Mark as Lost", null, 520);
    }

    function addLine(primaryControl) {
        var form = formFrom(primaryControl);
        if (!openOpportunity(form)) return;
        openDialog("addline", form, "Add Line", null, 560);
    }

    // Subgrid: parameters may arrive as (selected references, grid control) or not at all.
    function removeLines() {
        var refs = null, grid = null;
        for (var i = 0; i < arguments.length; i++) {
            var a = arguments[i];
            if (Array.isArray(a)) refs = a;
            else if (a && typeof a.getGrid === "function") grid = a;
        }
        var form = grid && grid.getParentForm ? grid.getParentForm() : formFrom(null);
        if (!grid && form) grid = form.getControl("OpportunityLines");
        var ids = [];
        if (refs) ids = refs.map(function (r) { return (r.Id || r.id || r).toString(); });
        else if (grid) grid.getGrid().getSelectedRows().forEach(function (row) { ids.push(row.getData().getEntity().getId()); });
        ids = ids.map(function (x) { return x.replace(/[{}]/g, "").toLowerCase(); });

        if (!form || !openOpportunity(form)) return;
        if (!ids.length) { alertText("Select one or more lines to remove."); return; }

        var oppId = recordId(form);
        Xrm.Navigation.openConfirmDialog({
            title: "Remove lines",
            text: "Remove " + ids.length + " line" + (ids.length > 1 ? "s" : "") + " from this Opportunity? The Total is recalculated, and any pending or approved approval is superseded.",
            confirmButtonLabel: "Remove"
        }).then(function (r) {
            if (!r.confirmed) return;
            Xrm.Utility.showProgressIndicator("Removing…");
            var chain = Promise.resolve();
            ids.forEach(function (lineId) {
                chain = chain.then(function () { return rowVersion("vn_opportunities", oppId); })
                    .then(function (rv) {
                        return callApi("vn_opportunities", oppId, "vn_EditOpportunityLine", { Operation: "Remove", ExpectedRowVersion: rv, LineId: lineId });
                    });
            });
            return chain.then(function () {
                Xrm.Utility.closeProgressIndicator();
                return form.data.refresh(false);
            }).then(function () {
                if (grid && grid.refresh) grid.refresh();
            }).catch(function (e) {
                Xrm.Utility.closeProgressIndicator();
                if (grid && grid.refresh) grid.refresh();
                alertText(e.message, "Could not remove");
            });
        });
    }

    // ---------------------------------------------------------------- Approval (EXT13)
    // Reads the deal's version and current request, then calls the approval action and refreshes the form.
    function runApproval(form, operation, progress, failTitle) {
        var id = recordId(form);
        Xrm.Utility.showProgressIndicator(progress);
        return Xrm.WebApi.retrieveRecord("vn_opportunity", id, "?$select=versionnumber,_vn_currentapproval_value")
            .then(function (deal) {
                var body = { Operation: operation, ExpectedRowVersion: String(deal.versionnumber) };
                if (operation === "Cancel") {
                    if (!deal._vn_currentapproval_value) throw new Error("This deal has no approval request to cancel.");
                    body.RequestId = deal._vn_currentapproval_value;
                }
                return callApi("vn_opportunities", id, "vn_ManageDealApproval", body);
            })
            .then(function (result) {
                Xrm.Utility.closeProgressIndicator();
                return form.data.refresh(false).then(function () { return alertText(result.Reason, "Approval"); });
            })
            .catch(function (e) {
                Xrm.Utility.closeProgressIndicator();
                alertText(e.message, failTitle);
            });
    }

    function submitApproval(primaryControl) {
        var form = formFrom(primaryControl);
        if (!openOpportunity(form)) return;
        var stage = value(form, "vn_stage");
        if (stage !== STAGES[2].value && stage !== STAGES[3].value) {
            alertText("Approval can only be requested at the Propose or Close stage. Use Advance Stage first.");
            return;
        }
        Xrm.Navigation.openConfirmDialog({
            title: "Submit for approval",
            text: "Ask the deal owner's manager to approve this deal? Adding or removing a line afterwards cancels the request.",
            confirmButtonLabel: "Submit"
        }).then(function (r) {
            if (r.confirmed) return runApproval(form, "Submit", "Submitting…", "Could not submit");
        });
    }

    function cancelApproval(primaryControl) {
        var form = formFrom(primaryControl);
        if (!openOpportunity(form)) return;
        var isAdmin = false;
        Xrm.Utility.getGlobalContext().userSettings.roles.forEach(function (role) {
            if (role.name === "Sales Administrator") isAdmin = true;
        });
        if (!isAdmin) {
            alertText("Only a Sales Administrator can cancel an approval request.");
            return;
        }
        Xrm.Navigation.openConfirmDialog({
            title: "Cancel approval request",
            text: "Cancel the request that is waiting for the manager? The deal can be submitted again afterwards.",
            confirmButtonLabel: "Cancel request",
            cancelButtonLabel: "Keep it"
        }).then(function (r) {
            if (r.confirmed) return runApproval(form, "Cancel", "Cancelling…", "Could not cancel");
        });
    }

    // ---------------------------------------------------------------- Email
    // Completes the email as Sent. PL03 checks it and marks a regarding New Lead as Contacted.
    function markEmailSent(primaryControl) {
        var form = formFrom(primaryControl);
        if (!form || !ensureSaved(form)) return;
        var status = value(form, "statuscode");
        if (status !== null && status !== 1 && status !== 8) { // 1 Draft, 8 Failed
            alertText("This email is already sent or closed.");
            return;
        }
        Xrm.Navigation.openConfirmDialog({
            title: "Mark as Sent",
            text: "Use this for an email you already sent outside the app, for example from Outlook. Nothing is sent now, and the record can't be changed afterwards.",
            confirmButtonLabel: "Mark as Sent"
        }).then(function (r) {
            if (!r.confirmed) return;
            Xrm.Utility.showProgressIndicator("Saving…");
            return Xrm.WebApi.updateRecord("email", recordId(form), { statecode: 1, statuscode: 3 })
                .then(function () {
                    Xrm.Utility.closeProgressIndicator();
                    return form.data.refresh(false);
                })
                .catch(function (e) {
                    Xrm.Utility.closeProgressIndicator();
                    alertText(e.message, "Could not mark as sent");
                });
        });
    }

    return {
        markEmailSent: markEmailSent,
        qualifyLead: qualifyLead,
        disqualifyLead: disqualifyLead,
        advanceStage: advanceStage,
        markWon: markWon,
        markLost: markLost,
        submitApproval: submitApproval,
        cancelApproval: cancelApproval,
        addLine: addLine,
        removeLines: removeLines
    };
})();
