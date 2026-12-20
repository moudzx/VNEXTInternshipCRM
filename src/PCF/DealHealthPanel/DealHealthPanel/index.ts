import { IInputs, IOutputs } from "./generated/ManifestTypes";
import { DealHealthView, DealHealthViewProps } from "./DealHealthView";
import * as React from "react";

export class DealHealthPanel implements ComponentFramework.ReactControl<IInputs, IOutputs> {

    constructor() {
        // Nothing to set up.
    }

    // Called once when the form opens. Nothing to prepare: React draws in updateView.
    public init(
        context: ComponentFramework.Context<IInputs>,
        notifyOutputChanged: () => void,
        state: ComponentFramework.Dictionary
    ): void {
        // Read-only control: notifyOutputChanged is never needed.
    }

    // Called whenever a bound field changes. Returns what React should draw.
    public updateView(context: ComponentFramework.Context<IInputs>): React.ReactElement {
        const p = context.parameters;
        const props: DealHealthViewProps = {
            facts: {
                stateCode: toStateCode(p.stateCode),
                expectedCloseDate: p.expectedCloseDate.raw ?? null,
                nextFollowupDate: p.nextFollowupDate.raw ?? null,
                lastProgressOn: p.lastProgressOn.raw ?? null,
            },
            stageLabel: p.stage.formatted ?? null,
            nextStep: p.nextStep.raw ?? null,
        };
        return React.createElement(DealHealthView, props);
    }

    // Read-only control: never sends values back to the form.
    public getOutputs(): IOutputs {
        return {};
    }

    // Called when the form closes. React removes the panel, and the panel's
    // cleanup (in DealHealthView) stops the once-a-minute timer.
    public destroy(): void {
        // Nothing else to release.
    }
}

// The "Status" property should be bound to statecode (0 = Open). If a form binds it to
// Status Reason (statuscode) instead, translate: status reason 1 = Open, anything else = closed.
const OPEN_STATE = 0;
const CLOSED_STATE = 1;
const OPEN_STATUS_REASON = 1;

function toStateCode(prop: ComponentFramework.PropertyTypes.OptionSetProperty): number | null {
    const value = prop.raw;
    if (value === null || value === undefined) return null;
    if (prop.attributes?.LogicalName === "statuscode") {
        return value === OPEN_STATUS_REASON ? OPEN_STATE : CLOSED_STATE;
    }
    return value;
}
