/*
 * VNEXT CRM — Contact main form (UX04).
 * Shows a Do Not Contact banner while vn_donotcontact is Yes, and updates it when the field changes.
 * Presentation only: the server and agents enforce Do Not Contact (CRM020); this banner never grants or blocks anything.
 * Register: form OnLoad -> VNEXT.ContactForm.onLoad (pass execution context).
 */
var VNEXT = window.VNEXT || {};
VNEXT.ContactForm = (function () {
    "use strict";

    var NOTIFICATION_ID = "vn_donotcontact_banner";
    var FIELD = "vn_donotcontact";

    function refresh(formContext) {
        var attribute = formContext.getAttribute(FIELD);
        if (attribute && attribute.getValue() === true) {
            formContext.ui.setFormNotification(
                "Do Not Contact: this contact must not receive customer-facing messages or drafts.",
                "WARNING",
                NOTIFICATION_ID);
        } else {
            formContext.ui.clearFormNotification(NOTIFICATION_ID);
        }
    }

    function onLoad(executionContext) {
        var formContext = executionContext.getFormContext();
        refresh(formContext);
        var attribute = formContext.getAttribute(FIELD);
        if (attribute) {
            attribute.addOnChange(function (changeContext) {
                refresh(changeContext.getFormContext());
            });
        }
    }

    return { onLoad: onLoad };
})();
window.VNEXT = VNEXT;
