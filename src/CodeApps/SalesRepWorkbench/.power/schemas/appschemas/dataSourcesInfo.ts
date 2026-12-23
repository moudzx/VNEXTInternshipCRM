/*!
 * Copyright (C) Microsoft Corporation. All rights reserved.
 * This file is auto-generated. Do not modify it manually.
 * Changes to this file may be overwritten.
 */

export const dataSourcesInfo = {
  "accounts": {
    "tableId": "",
    "version": "",
    "primaryKey": "accountid",
    "dataSourceType": "Dataverse",
    "apis": {}
  },
  "contacts": {
    "tableId": "",
    "version": "",
    "primaryKey": "contactid",
    "dataSourceType": "Dataverse",
    "apis": {}
  },
  "phonecalls": {
    "tableId": "",
    "version": "",
    "primaryKey": "activityid",
    "dataSourceType": "Dataverse",
    "apis": {}
  },
  "tasks": {
    "tableId": "",
    "version": "",
    "primaryKey": "activityid",
    "dataSourceType": "Dataverse",
    "apis": {}
  },
  "vn_leads": {
    "tableId": "",
    "version": "",
    "primaryKey": "vn_leadid",
    "dataSourceType": "Dataverse",
    "apis": {}
  },
  "vn_opportunities": {
    "tableId": "",
    "version": "",
    "primaryKey": "vn_opportunityid",
    "dataSourceType": "Dataverse",
    "apis": {}
  },
  "vn_qualifylead": {
    "tableId": "",
    "version": "",
    "primaryKey": "",
    "dataSourceType": "Dataverse",
    "apis": {
      "vn_QualifyLead": {
        "path": "/api/data/v9.2/vn_leads({id})/Microsoft.Dynamics.CRM.vn_QualifyLead",
        "method": "POST",
        "parameters": [
          {
            "name": "id",
            "in": "path",
            "required": true,
            "type": "string",
            "format": "guid"
          },
          {
            "name": "ExpectedRowVersion",
            "in": "body",
            "required": false,
            "type": "string"
          },
          {
            "name": "OpportunityName",
            "in": "body",
            "required": true,
            "type": "string"
          },
          {
            "name": "ExpectedCloseDate",
            "in": "body",
            "required": true,
            "type": "string",
            "format": "datetimeoffset"
          },
          {
            "name": "ExistingAccountId",
            "in": "body",
            "required": false,
            "type": "string",
            "format": "guid"
          },
          {
            "name": "ExistingContactId",
            "in": "body",
            "required": false,
            "type": "string",
            "format": "guid"
          }
        ],
        "responseInfo": {
          "200": {
            "type": "object"
          }
        }
      }
    }
  },
  "whoami": {
    "tableId": "",
    "version": "",
    "primaryKey": "",
    "dataSourceType": "Dataverse",
    "apis": {
      "WhoAmI": {
        "path": "/api/data/v9.2/WhoAmI",
        "method": "GET",
        "parameters": [],
        "responseInfo": {
          "200": {
            "type": "object"
          }
        }
      }
    }
  }
};
