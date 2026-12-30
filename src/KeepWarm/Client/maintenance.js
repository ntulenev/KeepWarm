import { elements } from "./ui.js";
import { recurring, range } from "./recurring.js";

/** @param {Document} doc @param {HTMLElement} dialog
 * @param {import("./types").Request} request @param {()=>void} dismiss
 * @param {import("./types").State} state @param {URLSearchParams} params */
export function showMaintenance(doc,dialog,request,dismiss,state,params) {
    const empty = state.emptyCalendars;
    if (!state.portals.length && !empty.length) return;
    const {el,button} = elements(doc);
    const portals = doc.createElement("select");
    portals.ariaLabel = "Maintenance portal";
    for (const p of state.portals) portals.add(new Option(p.name,p.name));
    for (const name of empty) portals.add(new Option(name + " · No jobs",name));
    const selected = params.get("portal");
    if (selected && (empty.includes(selected) || state.portals.some(p => p.name === selected))) portals.value = selected;
    const panel = el("section","","maintenance-panel");
    dialog.append(el("h3","Portal maintenance"),el("p","Scheduled slots are skipped. Manual runs remain available."),
        portals,panel);
    async function read() {
        const portal = portals.value;
        panel.replaceChildren(el("p","Loading calendar…"));
        try {
            const data = await request("settings/maintenance?portal=" + encodeURIComponent(portal));
            if (portal !== portals.value) return;
            const vacant = empty.includes(portal);
            panel.replaceChildren();
            if (vacant) panel.append(el("p","No jobs use this portal. New jobs will inherit any enabled maintenance."));
            if (!vacant || data.windows.length)
                panel.append(oneOff(doc,request,dismiss,portal,data.windows[0],vacant));
            if (!vacant || data.series.length)
                panel.append(recurring(doc,request,dismiss,portal,data.series[0],Date.parse(data.now),vacant));
        } catch {
            if (portal === portals.value) panel.replaceChildren(el("p","Calendar unavailable."),button("Retry",read));
        }
    }
    portals.onchange = read;
    void read();
}

/** @param {Document} doc @param {import("./types").Request} request @param {()=>void} dismiss
 * @param {string} portal @param {{starts:string,ends:string,announce:boolean}|undefined} current
 * @param {boolean} vacant */
function oneOff(doc,request,dismiss,portal,current,vacant) {
    const {el,button} = elements(doc);
    const box = el("div");
    const status = el("p",current ? "One-off · " + range(current) + (current.announce ? " · Announced" : "") :
        "No one-off window scheduled");
    status.role = "status";
    const duration = doc.createElement("input");
    duration.type = "number"; duration.min = "1"; duration.value = "30"; duration.required = true;
    const label = el("label","Minutes from now");
    label.append(duration);
    const plan = el("details");
    const fields = el("div","","calendar-fields");
    /** @param {string} title */
    function date(title) {
        const field = el("label",title);
        const input = doc.createElement("input");
        input.type = "datetime-local";
        input.required = true;
        field.append(input);
        fields.append(field);
        return input;
    }
    const start = date("Start (UTC)");
    const end = date("End (UTC)");
    const announce = doc.createElement("input");
    announce.type = "checkbox";
    const visibility = el("label","","publication-choice");
    visibility.append(announce,"Announce one-off window for public services");
    /** @param {"start"|"end"|"schedule"} action */
    async function change(action) {
        const scheduled = action === "schedule";
        if (scheduled && (!start.reportValidity() || !end.reportValidity())) return;
        if (action === "start" && !duration.reportValidity()) return;
        const window = scheduled ? {starts:start.value+"Z",ends:end.value+"Z",announce:announce.checked} :
            {durationMinutes:action === "start" ? duration.valueAsNumber : null};
        const message = scheduled ? "Schedule " + range({starts:start.value+"Z",ends:end.value+"Z"}) +
            (announce.checked ? " and announce these dates for approved public services" : "") :
            action === "start" ? "Start " + duration.value + " minutes of maintenance" : "End one-off maintenance";
        if (!confirm(message + " for " + portal + "?" +
            (current && action !== "end" ? " This replaces the existing one-off window." : ""))) return;
        try {
            await request("settings/maintenance","PUT",{portal,...window});
            dismiss();
        } catch (e) { status.textContent = e.message; }
    }
    const actions = el("div","","actions");
    actions.append(button("Start maintenance",() => change("start")),button("End maintenance",() => change("end")));
    plan.append(el("summary","Schedule a one-off window"),fields,visibility,
        button("Schedule window",() => change("schedule")));
    if (vacant) box.append(status,button("End maintenance",() => change("end")));
    else box.append(status,label,actions,plan);
    return box;
}
