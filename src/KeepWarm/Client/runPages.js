/** @typedef {import("./types").EventRow} Run */
/** @typedef {{items:Run[],cursor?:string}} Page */

/** @param {Page} prior @param {Page} next @param {boolean} more @param {number} floor */
export function combineRuns(prior, next, more, floor) {
    if (more) {
        const ids = new Set(prior.items.map(r => r.id));
        return {items:[...prior.items.filter(r => Date.parse(r.time) >= floor),
            ...next.items.filter(r => !ids.has(r.id))],cursor:next.cursor};
    }
    if (!next.cursor || !next.items.length || prior.items.length <= next.items.length) return next;
    // Keep an older tail only when its boundary is still in the refreshed page.
    // Timestamps can tie, so only an exact event ID proves continuity.
    const boundary = prior.items.findIndex(r => r.id === next.items[next.items.length - 1].id);
    if (boundary < 0) return next;
    const tail = prior.items.slice(boundary + 1).filter(r => Date.parse(r.time) >= floor);
    return tail.length ? {items:[...next.items,...tail],cursor:prior.cursor} : next;
}

/** @param {URLSearchParams} query @param {{from:string,to:string}} range */
export function exportUrl(query, range) {
    const snapshot = new URLSearchParams(query);
    snapshot.delete("cursor");
    snapshot.delete("includeSummary");
    snapshot.set("from",range.from);
    snapshot.set("to",range.to);
    return "/api/runs.csv?" + snapshot;
}
