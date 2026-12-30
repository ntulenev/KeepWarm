import { diagnostic, time } from "./format.js";
import { elements } from "./ui.js";
/** @typedef {import("./types").WarmingJob} Check */

/** @param {Check} job */
export function label(job) {
    return job.state[0].toUpperCase() + job.state.slice(1);
}

/** @param {Check} job */
export function reason(job) {
    const error = job.reason;
    if (!error) return label(job);
    if (error === "waiting") return "Waiting for a scheduled check";
    if (error === "gap") return "Recent scheduled results missing";
    if (error === "history") return "History writer unavailable";
    const cause = explain(error);
    return job.missed && (job.attemptOutcome === "failure" || job.attemptOutcome === "cancelled")
        ? explain(job.attemptReason || job.attemptOutcome) + " · " + cause : cause;
}

/** @param {string} error */
function explain(error) {
    if (error === "delayed") return "Scheduler ran late";
    if (error === "timeout") return "Request timed out";
    return diagnostic({error}) || "Scheduled check did not pass";
}

/** @param {string} now @param {string|null} iso */
export function elapsed(now,iso) {
    if (!iso) return "No recorded success";
    const minutes = Math.max(0,Math.floor((Date.parse(now)-Date.parse(iso))/60000));
    if (minutes < 1) return "Just now";
    if (minutes < 60) return minutes + " min ago";
    if (minutes < 1440) return Math.floor(minutes/60) + " h ago";
    return Math.floor(minutes/1440) + " d ago";
}

/** @param {number|null} rate */
function percent(rate) {
    return rate == null ? "—" : rate.toFixed(1) + "%";
}

/** @param {Document} doc @param {import("./types").Warming} report
 * @param {(query:Record<string,string>)=>void} history */
export function warmingPanel(doc, report, history) {
    const {el,button,hint} = elements(doc);
    const section = el("section","","warming");
    const slots = report.slots;
    const strip = el("div","","slot-counts");
    strip.append(el("strong","Scheduled checks"),hint("scheduled-help","scheduled checks",
        "Ran counts attempts. Passed counts successful checks. Both include missed slots in the total. " +
        "Manual runs and maintenance skips are excluded."));
    if (slots.eligible) {
        strip.append(el("span","Ran " + slots.attempted + "/" + slots.eligible + " · " + percent(slots.executionRate)),
            el("span","Passed " + slots.succeeded + "/" + slots.eligible + " · " + percent(slots.successRate)),
            el("span",slots.missed + " missed",slots.missed ? "warning" : ""));
    } else strip.append(el("small","No scheduled checks recorded in this range outside maintenance."));
    section.append(strip);
    const urgent = report.jobs.filter(j => j.attention).sort((a,b) =>
        b.missed - a.missed || (a.due || "").localeCompare(b.due || "") || a.name.localeCompare(b.name));
    const header = el("div","","attention-title");
    header.append(el("h2","Needs attention · " + urgent.length),hint("attention-help","jobs needing attention",
        "Current scheduled problems stay here when you change the chart range. A manual success cannot clear them."));
    for (const portal of report.portals) {
        if (portal.attention) header.append(el("small",portal.name + " · " + portal.attention));
    }
    section.append(header);
    if (!urgent.length) return section;
    const list = el("div","","attention-list");
    for (const job of urgent) {
        const row = el("div","","attention-row");
        const identity = el("div");
        identity.append(el("strong",job.name),el("small",job.portal));
        const cause = el("div");
        cause.append(el("span",label(job),"signal " + job.state),
            el("span",reason(job) + (job.missed ? " · " + job.missed + " missed" : "")));
        const last = el("div");
        last.append(el("span",elapsed(report.now,job.lastSuccess)),
            el("small",job.lastSuccess ? "Last success · " + time(job.lastSuccess) : "Scheduled checks"));
        const week = 7 * 86400000;
        const link = button("View runs",() => {
            const filter = {jobId:job.id,trigger:"scheduled",window:"7d"};
            const due = job.due && Date.parse(job.due);
            if (due && Date.parse(report.now) - due >= week) {
                history({...filter,from:new Date(due).toISOString(),to:report.now});
            } else history(filter);
        },"link");
        link.setAttribute("aria-label","Scheduled runs for " + job.name);
        link.dataset.focus = "scheduled-" + job.id;
        row.append(identity,cause,last,link);
        list.append(row);
    }
    section.append(list);
    return section;
}
