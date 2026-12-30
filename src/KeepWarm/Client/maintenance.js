import { elements } from "./ui.js";
import { time } from "./format.js";

/** @param {Document} doc @param {HTMLElement} dialog
 * @param {import("./types").Request} request @param {()=>void} dismiss
 * @param {import("./types").State} state @param {URLSearchParams} params */
export function showMaintenance(doc,dialog,request,dismiss,state,params) {
    const {el,button} = elements(doc);
    if (state.portals.length) {
        dialog.append(el("h3","Portal maintenance"),el("p","Scheduled slots are skipped. Manual runs remain available."));
        const portals = doc.createElement("select");
        portals.ariaLabel = "Maintenance portal";
        for (const p of state.portals) portals.add(new Option(p.name,p.name));
        if (state.portals.some(p => p.name === params.get("portal"))) portals.value = params.get("portal");
        const status = el("p");
        const duration = doc.createElement("input");
        duration.type = "number"; duration.min = "1"; duration.value = "30"; duration.required = true;
        const label = el("label","Minutes from now");
        label.append(duration);
        /** @param {boolean} start */
        async function change(start) {
            if (start && !duration.reportValidity()) return;
            const durationMinutes = start ? duration.valueAsNumber : null;
            if (!confirm((start ? "Start maintenance for " : "End maintenance for ") + portals.value + "?")) return;
            try {
                await request("settings/maintenance","PUT",{portal:portals.value,durationMinutes});
                dismiss();
            } catch (e) { status.textContent = e.message; }
        }
        const actions = el("div","","actions");
        actions.append(button("Start maintenance",() => change(true)),button("End maintenance",() => change(false)));
        function describe() {
            const w = state.portals.find(p => p.name === portals.value)?.maintenance;
            status.textContent = w ? time(w.starts) + " – " + time(w.ends) : "No maintenance scheduled";
        }
        portals.onchange = describe;
        describe();
        dialog.append(portals,status,label,actions);
    }
}
