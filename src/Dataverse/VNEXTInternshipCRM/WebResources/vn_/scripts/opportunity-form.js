/*
 * VNEXT CRM — Opportunity main form.
 * Hides Closed Amount on a Lost deal (the server always records 0.00 there, which is only noise).
 * Re-applied after every data load, so it also updates when Mark Lost refreshes the form.
 * Presentation only: the value is still stored and still used by views and reports.
 * Register: form OnLoad -> VNEXT.OpportunityForm.onLoad (pass execution context).
 */
var VNEXT = window.VNEXT || {};
VNEXT.OpportunityForm = (function () {
    "use strict";

    var LOST = 127440001; // vn_opportunity statuscode (Inactive)

    function apply(formContext) {
        var status = formContext.getAttribute("statuscode");
        var control = formContext.getControl("vn_closedamount");
        if (control) control.setVisible(!(status && status.getValue() === LOST));
    }

    function onLoad(executionContext) {
        var formContext = executionContext.getFormContext();
        apply(formContext);
        formContext.data.addOnLoad(function () { apply(formContext); });
    }

    return { onLoad: onLoad };
})();
window.VNEXT = VNEXT;
