import * as React from "react";
import { Badge, BadgeProps, Text, makeStyles, mergeClasses, tokens } from "@fluentui/react-components";
import { evaluateHealth, dateOnlyKey, DealFacts, HealthStatus } from "./health";

// What the panel needs from index.ts
export interface DealHealthViewProps {
    facts: DealFacts;
    stageLabel: string | null;
    nextStep: string | null;
}

// Words and badge color for each status. The words are always shown, so color is never the only signal.
const STATUS_UI: Record<HealthStatus, { label: string; color: BadgeProps["color"]; summary: string }> = {
    Healthy: { label: "Healthy", color: "success", summary: "No risk rules are triggered." },
    AtRisk: { label: "At Risk", color: "danger", summary: "This deal needs attention." },
    Closed: { label: "Closed", color: "informative", summary: "The deal is closed, so no risk is shown." },
    DataUnavailable: { label: "Data unavailable", color: "warning", summary: "Some dates are missing, so health can't be judged." },
};

const ONE_MINUTE_MS = 60 * 1000;

// Styles use Fluent "tokens", so colors, spacing and fonts match the Power Apps theme.
const useStyles = makeStyles({
    panel: {
        boxSizing: "border-box",
        width: "100%",
        display: "flex",
        flexDirection: "column",
        rowGap: tokens.spacingVerticalM,
        padding: `${tokens.spacingVerticalM} ${tokens.spacingHorizontalL}`,
        backgroundColor: tokens.colorNeutralBackground1,
        border: `${tokens.strokeWidthThin} solid ${tokens.colorNeutralStroke2}`,
        borderLeftWidth: tokens.strokeWidthThickest,
        borderRadius: tokens.borderRadiusMedium,
        ":focus-visible": { outline: `${tokens.strokeWidthThick} solid ${tokens.colorStrokeFocus2}`, outlineOffset: "2px" },
    },
    // Colored left edge per status (the badge text still says the status)
    healthy: { borderLeftColor: tokens.colorPaletteGreenBorderActive },
    atRisk: { borderLeftColor: tokens.colorPaletteRedBorderActive },
    closed: { borderLeftColor: tokens.colorNeutralStroke1 },
    unavailable: { borderLeftColor: tokens.colorPaletteYellowBorderActive },

    header: { display: "flex", alignItems: "center", flexWrap: "wrap", columnGap: tokens.spacingHorizontalM, rowGap: tokens.spacingVerticalXS },
    summary: { color: tokens.colorNeutralForeground2 },
    reasons: {
        margin: 0,
        paddingLeft: tokens.spacingHorizontalXL,
        display: "flex",
        flexDirection: "column",
        rowGap: tokens.spacingVerticalXXS,
    },
    facts: {
        display: "grid",
        gridTemplateColumns: "repeat(auto-fit, minmax(150px, 1fr))", // one row on wide screens, wraps on narrow ones
        columnGap: tokens.spacingHorizontalL,
        rowGap: tokens.spacingVerticalS,
        margin: 0,
        paddingTop: tokens.spacingVerticalS,
        borderTop: `${tokens.strokeWidthThin} solid ${tokens.colorNeutralStroke2}`,
    },
    fact: { display: "flex", flexDirection: "column", rowGap: tokens.spacingVerticalXXS, minWidth: 0 },
    factLabel: { margin: 0, color: tokens.colorNeutralForeground3 },
    factValue: { margin: 0, overflowWrap: "anywhere" },
    asOf: { color: tokens.colorNeutralForeground3 },
});

export const DealHealthView: React.FC<DealHealthViewProps> = ({ facts, stageLabel, nextStep }) => {
    const styles = useStyles();

    // "now" lives in React state; the timer refreshes it once a minute.
    const [now, setNow] = React.useState(() => new Date());
    React.useEffect(() => {
        const id = window.setInterval(() => setNow(new Date()), ONE_MINUTE_MS);
        return () => window.clearInterval(id); // cleanup: runs when the control is removed (destroy)
    }, []);

    const result = evaluateHealth(facts, now);
    const ui = STATUS_UI[result.status];
    const edge = {
        Healthy: styles.healthy,
        AtRisk: styles.atRisk,
        Closed: styles.closed,
        DataUnavailable: styles.unavailable,
    }[result.status];
    const heading = result.status === "AtRisk" ? "Why it needs attention" : "What is missing";

    return (
        <section className={mergeClasses(styles.panel, edge)} aria-label="Deal health" tabIndex={0}>
            {/* 1. Status — announced by screen readers when it changes */}
            <div className={styles.header} role="status" aria-live="polite">
                <Text size={400} weight="semibold">Deal health</Text>
                <Badge appearance="filled" color={ui.color} size="large">{ui.label}</Badge>
                <Text className={styles.summary}>{ui.summary}</Text>
            </div>

            {/* 2. Reasons (At Risk) or missing data (Data unavailable) */}
            {result.reasons.length > 0 && (
                <div>
                    <Text weight="semibold" block>{heading}</Text>
                    <ul className={styles.reasons} aria-label={heading}>
                        {result.reasons.map((r) => (
                            <li key={r}><Text>{r}</Text></li>
                        ))}
                    </ul>
                </div>
            )}

            {/* 3. The source values the decision used */}
            <dl className={styles.facts}>
                <Fact label="Stage" value={stageLabel} />
                <Fact label="Next step" value={nextStep} />
                <Fact label="Expected close" value={facts.expectedCloseDate ? dateOnlyKey(facts.expectedCloseDate) : null} />
                <Fact label="Next follow-up" value={facts.nextFollowupDate ? dateOnlyKey(facts.nextFollowupDate) : null} />
                <Fact label="Last progress" value={facts.lastProgressOn ? utcText(facts.lastProgressOn) : null} />
            </dl>

            {/* 4. When it was calculated */}
            <Text size={200} className={styles.asOf}>Checked {utcText(now)}</Text>
        </section>
    );
};

// One label/value pair in the facts list. "—" when the field is empty.
const Fact: React.FC<{ label: string; value: string | null }> = ({ label, value }) => {
    const styles = useStyles();
    return (
        <div className={styles.fact}>
            <dt className={styles.factLabel}><Text size={200}>{label}</Text></dt>
            <dd className={styles.factValue}><Text weight="semibold">{value ?? "—"}</Text></dd>
        </div>
    );
};

// "2026-12-17 14:05 UTC"
function utcText(d: Date): string {
    return d.toISOString().replace("T", " ").slice(0, 16) + " UTC";
}
