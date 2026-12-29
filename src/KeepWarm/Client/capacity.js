import { time } from "./format.js";

/** @param {{workers:number,free:number,staggerSeconds:number,peak:number,missed:number,starts:string[]}} preview
 * @param {number} [interval] */
export function capacity(preview,interval) {
    const {workers,free,staggerSeconds,peak,missed,starts} = preview;
    const due = interval ? [0,1,2].map(n => new Date(Date.parse(starts[0])+n*interval*1000).toISOString()) : starts;
    const times = due.slice(0,3).map(iso => time(iso)).join(" · ");
    const extra = due.length > 3 ? " and " + (due.length-3) + " more" : "";
    const detail = "Next due " + times + extra + ". Stagger " + staggerSeconds + " s. " +
        "Peak " + peak + " due together over the next three slots. " + free + "/" + workers + " workers free now. " +
        "Due times include slots skipped during maintenance.";
    return missed ? detail + " Up to " + missed + " could miss the busiest tick at this occupancy. " +
        "Consider smaller batches or increasing the stagger." : detail;
}
