/*
 * VNEXT CRM — Opportunity main form. Presentation only: the plug-ins enforce every rule.
 *   - Hides Closed Amount on a Lost deal (the server always records 0.00 there, which is only noise).
 *   - Shows a message at the top about the manager's approval: needed, waiting, approved or rejected.
 * Both run again after every data load, so they also update when a command refreshes the form.
 * Register: form OnLoad -> VNEXT.OpportunityForm.onLoad (pass execution context).
 */
var VNEXT = window.VNEXT || {};
VNEXT.OpportunityForm = (function () {
    "use strict";

    var OPEN = 1;         // vn_opportunity statuscode (Active)
    var LOST = 127440001; // vn_opportunity statuscode (Inactive)
    var PROPOSE = 100000002; // vn_stage; Close is higher
    var RESULT = { Pending: 100000000, Approved: 100000001, Rejected: 100000002 }; // vn_result
    var MESSAGE_ID = "vnext_approval";

    function hideClosedAmountWhenLost(formContext) {
        var status = formContext.getAttribute("statuscode");
        var control = formContext.getControl("vn_closedamount");
        if (control) control.setVisible(!(status && status.getValue() === LOST));
    }

    // The limits come from the environment variables the plug-ins use. A current value beats the default.
    function loadLimits() {
        return Xrm.WebApi.retrieveMultipleRecords("environmentvariabledefinition",
            "?$select=schemaname,defaultvalue" +
            "&$expand=environmentvariabledefinition_environmentvariablevalue($select=value)" +
            "&$filter=schemaname eq 'vn_ApprovalAmount' or schemaname eq 'vn_ApprovalDiscount'"
        ).then(function (result) {
            var limits = {};
            result.entities.forEach(function (row) {
                var current = row.environmentvariabledefinition_environmentvariablevalue[0];
                limits[row.schemaname] = Number(current ? current.value : row.defaultvalue);
            });
            return { amount: limits.vn_ApprovalAmount, discount: limits.vn_ApprovalDiscount };
        });
    }

    function approvalMessage(deal, limits) {
        var request = deal.vn_CurrentApproval;
        if (deal.statuscode !== OPEN) return null;
        if (request && request.vn_result === RESULT.Pending)
            return { level: "INFO", text: "This deal is waiting for the manager's decision." };
        if (request && request.vn_result === RESULT.Approved)
            return { level: "INFO", text: "The manager approved this deal. Adding or removing a line cancels the approval." };
        if (request && request.vn_result === RESULT.Rejected)
            return { level: "WARNING", text: "The manager rejected this deal: “" + request.vn_responsecomments +
                "”. Add or remove a line before you submit it again." };
        if (!(deal.vn_total_base >= limits.amount || deal.vn_maximumdiscount > limits.discount)) return null;
        return {
            level: "WARNING",
            text: "This deal needs the manager's approval before it can be Won. " + (deal.vn_stage >= PROPOSE
                ? "Use Submit for Approval when the prices are final."
                : "You can submit it once it reaches the Propose stage.")
        };
    }

    function showApprovalMessage(formContext) {
        var id = formContext.data.entity.getId().replace(/[{}]/g, "");
        if (!id) return;
        Promise.all([
            Xrm.WebApi.retrieveRecord("vn_opportunity", id,
                "?$select=statuscode,vn_stage,vn_total_base,vn_maximumdiscount" +
                "&$expand=vn_CurrentApproval($select=vn_result,vn_responsecomments)"),
            loadLimits()
        ]).then(function (results) {
            var message = approvalMessage(results[0], results[1]);
            formContext.ui.clearFormNotification(MESSAGE_ID);
            if (message) formContext.ui.setFormNotification(message.text, message.level, MESSAGE_ID);
        }).catch(function (error) {
            // The message is only a reminder, so a failed read must not disturb the form.
            console.error("Approval message could not be loaded.", error);
            formContext.ui.clearFormNotification(MESSAGE_ID);
        });
    }

    function onLoad(executionContext) {
        var formContext = executionContext.getFormContext();
        function refresh() {
            hideClosedAmountWhenLost(formContext);
            showApprovalMessage(formContext);
        }
        refresh();
        formContext.data.addOnLoad(refresh);
    }

    return { onLoad: onLoad };
})();
window.VNEXT = VNEXT;
