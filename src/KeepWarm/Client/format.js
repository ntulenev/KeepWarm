/** @param {string} iso @param {boolean} [exact] */
export function time(iso, exact = false) {
    if (!iso) return "—";
    const date = new Date(iso);
    if (exact) return date.toISOString();
    const day = date.toDateString() === new Date().toDateString() ? "" :
        date.toLocaleDateString(undefined, {dateStyle:"medium"}) + " ";
    return day + date.toLocaleTimeString("en-GB");
}
/** @param {number} seconds */
export function interval(seconds) {
    if (seconds % 3600 === 0) return seconds/3600 + " h";
    return seconds % 60 ? seconds + " s" : seconds/60 + " min";
}
/** @param {number} value */
export function ms(value) { return value == null ? "—" : value + " ms"; }
/** @param {import("./types").Job[]} jobs @param {URLSearchParams} filters */
export function filterJobs(jobs, filters) {
    const term = filters.get("q")?.trim().toLowerCase() || "";
    const enabled = filters.get("enabled");
    const outcome = filters.get("outcome");
    const method = filters.get("method");
    return jobs.filter(j => (!method || method === j.method)
        && (!enabled || j.enabled === (enabled === "Enabled"))
        && (!outcome || (j.latest?.outcome || "never") === outcome)
        && [j.name,j.description,j.url].join(" ").toLowerCase().includes(term))
        .sort((a,b) => Number(b.latest?.outcome === "failure") -
            Number(a.latest?.outcome === "failure") || a.name.localeCompare(b.name));
}
/** @param {string} url */
export function preview(url) {
    try {
        const parsed = new URL(url);
        if (!["http:","https:"].includes(parsed.protocol) || parsed.username || parsed.password
            || url.includes("#")) return "";
        return parsed.origin + parsed.pathname + (parsed.search ? "?…" : "");
    } catch { return ""; }
}
/** @param {{error:string,method?:string}} event */
export function diagnostic(event) {
    /** @type {Record<string,string>} */
    const reasons = {
        maintenance:"Scheduled maintenance", busy:"Previous attempt still running", capacity:"Worker pool full",
        delayed:"Earlier slot missed", policy:"Blocked by destination policy",
        connection:"Connection failed", tls:"TLS handshake failed", dns:"DNS resolution failed",
        response_limit:"Response exceeded the size limit", transport:"Transport error",
        content:"Response content mismatch", slow:"Response exceeded time threshold",
        http:"Unexpected HTTP status", cancelled:"Cancelled during shutdown",
        timeout:event.method === "GET" ? "Request timed out" :
            "Request timed out · Outcome at target unknown"
    };
    return reasons[event.error] || "";
}
