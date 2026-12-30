import { elements } from "./ui.js";

/** @typedef {{name:string,portal:string,status:string,maintenance:{starts:string,ends:string}|null,uptime:number|null,chart:(number|null)[]}} Entry */
/** @typedef {{asOf:string,jobs:Entry[],incompleteHours:boolean[]}} Report */
const hour = 3600000;
const refresh = 30000;
const time = new Intl.DateTimeFormat("en-GB",{hour:"2-digit",minute:"2-digit",timeZone:"UTC"});

/** @param {number|null} rate */
function percent(rate) {
    return rate === null ? "—" : rate.toFixed(2).replace(/\.00$/,"") + "%";
}

/** @param {Document} doc @param {Report} data */
export function draw(doc,data) {
    const {el} = elements(doc);
    const body = doc.createDocumentFragment();
    const overview = el("div","","overview");
    const healthy = data.jobs.filter(entry => entry.status === "healthy").length;
    overview.append(el("h1","Service status"),el("span",data.jobs.length ?
        healthy + " of " + data.jobs.length + " jobs healthy" : "No jobs yet"));
    body.append(overview);
    if (!data.jobs.length) return body;

    const guide = el("div","","key");
    guide.append(el("span","All passed","passed"),el("span","Some failed","partial"),
        el("span","All failed","failed"),el("span","No checks","absent"));
    const partial = data.incompleteHours.some(Boolean);
    if (partial) {
        guide.append(el("span","Incomplete history","incomplete"));
        body.append(el("p","Some history is missing. Uptime covers recorded checks only.","coverage-note"));
    }
    body.append(guide);
    const end = Date.parse(data.asOf);
    let portal = "";
    let group = el("section");
    for (const entry of data.jobs) {
        if (portal !== entry.portal) {
            portal = entry.portal;
            group = el("section");
            const heading = el("div","","columns");
            const range = el("div","","range");
            range.append(el("span","24 hours ago"),el("span","Now"));
            heading.append(el("h2",portal),el("span","Status"),range,el("span","Uptime"));
            group.append(heading);
            body.append(group);
        }
        const row = el("div","","service");
        const state = el("span",entry.status,"condition " + entry.status);
        const chart = el("div","","hours");
        chart.setAttribute("role","img");
        const descriptions = entry.chart.map((rate,i) => {
            const start = end - (entry.chart.length-i)*hour;
            const label = time.format(start) + "–" + time.format(start + hour) + " UTC · " +
                (data.incompleteHours[i] ? "Incomplete history" : rate === null ? "No checks" : percent(rate));
            const cell = el("span","",data.incompleteHours[i] ? "incomplete" : rate === null ? "absent" : rate === 100 ? "passed" :
                rate === 0 ? "failed" : "partial");
            cell.title = label;
            chart.append(cell);
            return label;
        });
        chart.setAttribute("aria-label",entry.name + " hourly uptime. " + descriptions.join(", "));
        row.append(el("h3",entry.name),state,chart,el("strong",percent(entry.uptime) + (partial && entry.uptime !== null ? "*" : "")));
        group.append(row);
        if (entry.maintenance) {
            /** @param {string} value */
            const stamp = value => new Date(value).toISOString().slice(0,16).replace("T"," ");
            const range = stamp(entry.maintenance.starts) + " – " + stamp(entry.maintenance.ends) + " UTC";
            group.append(el("p","Scheduled maintenance · " + entry.name + " · " + range,"maintenance-notice"));
        }
    }
    body.append(el("p","Uptime is the percentage of completed scheduled checks that passed in the last 24 hours. " +
        "Manual runs and skipped checks are excluded.","basis"));
    return body;
}

/** @param {Document} doc */
export function showStatus(doc) {
    const report = doc.getElementById("report");
    const updated = doc.getElementById("updated");
    let timer = 0;
    let generation = 0;
    async function load() {
        const current = ++generation;
        try {
            const response = await fetch("/public/data",{credentials:"omit",cache:"no-store",
                signal:AbortSignal.timeout(10000)});
            if (response.status === 404) {
                if (current !== generation) return;
                report.replaceChildren();
                updated.textContent = "This dashboard is private.";
                timer = window.setTimeout(load,refresh);
                return;
            }
            if (!response.ok) throw new Error();
            const data = await response.json();
            if (current !== generation) return;
            report.replaceChildren(draw(doc,data));
            updated.textContent = "Updated " + time.format(Date.parse(data.asOf)) + " UTC · Refreshes every 30s";
        } catch {
            if (current !== generation) return;
            report.replaceChildren();
            updated.textContent = "Status unavailable. Retrying in 30 seconds.";
        }
        timer = window.setTimeout(load,refresh);
    }
    window.addEventListener("pagehide",() => {
        generation++;
        window.clearTimeout(timer);
        report.replaceChildren();
    });
    window.addEventListener("pageshow",event => { if (event.persisted) void load(); });
    void load();
}
