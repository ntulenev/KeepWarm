/** @typedef {import("./types").EventRow} Run */
/** @typedef {{items:Run[],cursor?:string}} Page */

/** @param {Page} prior @param {Page} next @param {boolean} more @param {number} floor */
export function combineRuns(prior, next, more, floor) {
    if (more) {
        const ids = new Set(prior.items.map(r => r.id));
        return {items:[...prior.items.filter(r => Date.parse(r.time) >= floor),
            ...next.items.filter(r => !ids.has(r.id))],cursor:next.cursor};
    }
    // A delayed record may land behind an unchanged first page. Only an
    // explicit continuation can reuse a previous page.
    return next;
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
