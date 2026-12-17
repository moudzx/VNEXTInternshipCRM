using System;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Query;

namespace VNEXTInternshipCRM.Plugins.Guards
{
    /// <summary>
    /// Normalizes the supported write messages (Create, Update, Delete, Assign, SetState,
    /// SetStateDynamicEntity) into one shape so each guard rule is written once.
    /// </summary>
    public sealed class GuardRequest
    {
        public string Message { get; }
        public string Table { get; }
        public Guid Id { get; }

        /// <summary>Attributes being written. For SetState this holds statecode/statuscode only.</summary>
        public Entity Changes { get; }

        public bool IsCreate => Message == "Create";
        public bool IsUpdate => Message == "Update";
        public bool IsDelete => Message == "Delete";
        public bool IsAssign => Message == "Assign";
        public bool IsSetState => Message == "SetState" || Message == "SetStateDynamicEntity";

        /// <summary>True when Changes is the live pipeline Target (attributes added here are saved).</summary>
        public bool CanAmendTarget => IsCreate || IsUpdate;

        public GuardRequest(IPluginExecutionContext context)
        {
            Message = context.MessageName;
            Table = context.PrimaryEntityName;
            Id = context.PrimaryEntityId;

            var input = context.InputParameters;
            if ((IsCreate || IsUpdate) && input.Contains("Target") && input["Target"] is Entity entity)
            {
                Changes = entity;
                if (entity.Id != Guid.Empty) Id = entity.Id;
            }
            else if (IsSetState && input.Contains("EntityMoniker") && input["EntityMoniker"] is EntityReference moniker)
            {
                Id = moniker.Id;
                Changes = new Entity(Table, moniker.Id);
                if (input.Contains("State") && input["State"] is OptionSetValue state) Changes["statecode"] = state;
                if (input.Contains("Status") && input["Status"] is OptionSetValue status) Changes["statuscode"] = status;
            }
            else
            {
                if (input.Contains("Target") && input["Target"] is EntityReference reference) Id = reference.Id;
                Changes = new Entity(Table, Id);
            }
        }

        public bool Has(string attribute) => Changes.Contains(attribute);

        public int? NewOption(string attribute) =>
            Changes.Contains(attribute) ? (Changes[attribute] as OptionSetValue)?.Value : null;

        /// <summary>Current saved row (null on Create).</summary>
        public Entity LoadCurrent(IOrganizationService reader, params string[] columns)
        {
            if (IsCreate || Id == Guid.Empty) return null;
            return reader.Retrieve(Table, Id, new ColumnSet(columns));
        }

        /// <summary>Current values overlaid with the values being written.</summary>
        public static Entity Merge(Entity current, Entity changes)
        {
            var merged = new Entity(changes.LogicalName, changes.Id);
            if (current != null) foreach (var a in current.Attributes) merged[a.Key] = a.Value;
            foreach (var a in changes.Attributes) merged[a.Key] = a.Value;
            return merged;
        }

        public static bool IsBlank(Entity entity, string attribute)
        {
            if (!entity.Contains(attribute) || entity[attribute] == null) return true;
            return entity[attribute] is string s && string.IsNullOrWhiteSpace(s);
        }

        public static int State(Entity entity) =>
            entity?.GetAttributeValue<OptionSetValue>("statecode")?.Value ?? 0;
    }
}
