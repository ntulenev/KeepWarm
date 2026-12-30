import { elements } from "./ui.js";
import { ms, time } from "./format.js";

/** @param {import("./types").Certificate} cert */
function renewal(cert) {
    if (cert.expired) return "Last observed certificate has expired";
    const left = cert.days === 1 ? "within a day" : "in " + cert.days + " days";
    return (cert.critical ? "Urgent · " : "") + "TLS certificate expires " + left;
}

/** @param {import("./types").Risk} risk */
function latency(risk) {
    if (risk.degraded) return "Slower than usual · " + risk.slowCount + " consecutive checks";
    if (risk.possibleColdStart) return "Possible cold start · isolated spike";
    return "";
}

/** @param {Document} doc @param {import("./types").Warming} report
 * @param {(type:string,id:string)=>void} open */
export function riskPanel(doc,report,open) {
    const {el,button} = elements(doc);
    const section = el("section","","risks");
    const header = el("div","","risk-title");
    const list = el("div","","risk-list");
    const jobs = report.jobs.filter(j => j.risk && j.risk.active &&
        (j.risk.certificate?.warning || latency(j.risk)));
    jobs.sort((a,b) => (a.risk.certificate?.days ?? Infinity) - (b.risk.certificate?.days ?? Infinity));
    header.append(el("h2","Upcoming risks · " + jobs.length),el("small","Latest observations · enabled jobs"));
    section.append(header);
    if (!jobs.length) return section;
    for (const job of jobs) {
        const risk = job.risk;
        const row = el("div","","risk-row");
        const signals = el("div");
        const cert = risk.certificate;
        if (cert?.warning) signals.append(el("div",renewal(cert),cert.critical ? "failure" : "signal degraded"));
        const change = latency(risk);
        if (change) signals.append(el("div",change + " · " + ms(risk.latestMs) +
            " vs " + ms(risk.baselineMs) + " median"));
        row.append(button(job.portal + " / " + job.name,() => open("job",job.id),"link"),signals);
        list.append(row);
    }
    section.append(list);
    return section;
}

/** @param {Document} doc @param {HTMLElement} table @param {import("./types").Risk} risk */
export function riskFields(doc,table,risk) {
    const {field} = elements(doc);
    const cert = risk.certificate;
    if (cert) {
        field(table,"TLS expiry UTC",time(cert.expires,true));
        field(table,"Last verified UTC",time(cert.observed,true));
        if (cert.warning) field(table,"Certificate",renewal(cert));
    } else if (risk.https) field(table,"TLS expiry","No verified certificate in retained history");
    if (risk.baselineMs != null) {
        field(table,"Earlier median",ms(risk.baselineMs));
        if (risk.latestMs != null) field(table,"Latest scheduled check",ms(risk.latestMs));
        if (latency(risk)) field(table,"Latency",latency(risk));
    } else field(table,"Latency baseline","Waiting for comparable scheduled checks");
}
