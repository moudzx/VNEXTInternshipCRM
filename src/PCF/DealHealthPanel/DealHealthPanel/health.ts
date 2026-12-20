// health.ts — the Deal Health rules (BR30). No screen code here, only logic.

// The four possible results
export type HealthStatus = "Healthy" | "AtRisk" | "Closed" | "DataUnavailable";

// What the control receives from the form (empty fields arrive as null)
export interface DealFacts {
    stateCode: number | null;          // 0 = Open, anything else = closed
    expectedCloseDate: Date | null;    // date only
    nextFollowupDate: Date | null;     // date only
    lastProgressOn: Date | null;       // date and time (a real moment)
}

// What the rules give back
export interface HealthResult {
    status: HealthStatus;
    reasons: string[];   // why it's At Risk, or which data is missing
}

const OPEN = 0;
const STALE_DAYS = 14;
const DAY_MS = 24 * 60 * 60 * 1000;

// "2026-12-17" for today in UTC
export function utcToday(now: Date): string {
    return now.toISOString().slice(0, 10);
}

// "2026-12-17" for a date-only field (it has no time zone, so we use its own day)
export function dateOnlyKey(d: Date): string {
    const y = d.getFullYear();
    const m = String(d.getMonth() + 1).padStart(2, "0");
    const day = String(d.getDate()).padStart(2, "0");
    return `${y}-${m}-${day}`;
}

export function evaluateHealth(facts: DealFacts, now: Date): HealthResult {
    // 1. Status itself is missing
    if (facts.stateCode === null) {
        return { status: "DataUnavailable", reasons: ["Status is missing."] };
    }

    // 2. Closed deals never show a risk
    if (facts.stateCode !== OPEN) {
        return { status: "Closed", reasons: [] };
    }

    // 3. Any required date missing → Data unavailable (never "Healthy")
    const missing: string[] = [];
    if (!facts.expectedCloseDate) missing.push("Expected Close Date is missing.");
    if (!facts.nextFollowupDate) missing.push("Next Follow-up Date is missing.");
    if (!facts.lastProgressOn) missing.push("Last Progress On is missing.");
    if (missing.length > 0) {
        return { status: "DataUnavailable", reasons: missing };
    }

    // 4. Check every risk rule and collect all reasons that apply
    const today = utcToday(now);
    const reasons: string[] = [];

    const closeKey = dateOnlyKey(facts.expectedCloseDate!);
    if (closeKey < today) {
        reasons.push(`Expected Close Date ${closeKey} is before today (${today} UTC).`);
    }

    const followKey = dateOnlyKey(facts.nextFollowupDate!);
    if (followKey < today) {
        reasons.push(`Next Follow-up Date ${followKey} is before today (${today} UTC).`);
    }

    const ageMs = now.getTime() - facts.lastProgressOn!.getTime();
    if (ageMs > STALE_DAYS * DAY_MS) {
        const days = Math.floor(ageMs / DAY_MS);
        const when = facts.lastProgressOn!.toISOString().replace("T", " ").slice(0, 16);
        reasons.push(`No progress for ${days} days (last progress ${when} UTC, limit ${STALE_DAYS} days).`);
    }

    return reasons.length > 0
        ? { status: "AtRisk", reasons }
        : { status: "Healthy", reasons: [] };
}