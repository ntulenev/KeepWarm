import { riskSettings } from "./riskSettings.js";
import { publicationControl } from "./publication.js";
import { showAlerts } from "./alerts.js";
import { showMaintenance } from "./maintenance.js";
import { showChanges } from "./changes.js";
import { elements } from "./ui.js";
import { time } from "./format.js";

/** @param {Document} doc @param {HTMLElement} dialog
 * @param {import("./types").Request} request @param {()=>void} dismiss
 * @param {import("./types").State} state @param {URLSearchParams} params */
export function showSettings(doc,dialog,request,dismiss,state,params) {
    const {el,button} = elements(doc);
    const h = state.history;
    const label = el("label","Retention in days");
    label.dataset.help = "retention";
    const days = doc.createElement("input");
    days.type = "number"; days.min = "1"; days.max = "365"; days.required = true;
    days.value = String(h.days);
    label.append(days);
    const info = el("p","Cutoff · " + time(h.cutoff));
    const save = button("Review change",async () => {
        if (!days.reportValidity()) return;
        const value = Number(days.value);
        save.disabled = true;
        try {
            const preview = await request("settings/history?days=" + value);
            if (preview.expected !== h.days) throw new Error("Settings changed. Reopen this panel.");
            const prompt = "Keep " + value + " days for all portals. Cutoff " +
                time(preview.cutoff) + ". About " + preview.count + " older run records will expire permanently. Schedule changes follow the same cutoff.";
            info.textContent = prompt;
            if (!confirm(prompt)) return;
            await request("settings/history","PUT",{days:value,expected:h.days,confirmed:true});
            dismiss();
        } catch (e) { info.textContent = e.message; }
        finally { save.disabled = false; }
    },"primary");
    dialog.append(el("h2","Settings"),publicationControl(doc,request),el("h3","History"),
        el("p","One window for all portals. Expired records cannot be restored."),label,info,save,
        el("h3","History status"),el("p",h.pending + " queued · " + Math.ceil(h.lagSeconds) + " s lag · " + h.dropped + " dropped in total · " +
            (h.writeFailed ? "Retrying writes" : h.recovering ? "Waiting for a fresh write" : "Writer active")),
        el("p","Last cleanup · " + (h.lastCleanup ? time(h.lastCleanup) : "Pending") +
            " · " + h.deleted + " deleted" + (h.cleanupFailed ? " · Cleanup failed" : "")));
    const s = state.scheduler;
    dialog.append(el("h3","Scheduler"),el("p",s.active + " active · " + s.overdue + " overdue · " +
        s.stalled + " stalled"),el("small","Recent 5 min · " + s.missed + " missed slots · " +
            s.peakDelayMs + " ms peak dispatch delay"));
    dialog.append(riskSettings(doc,request,dismiss));
    showAlerts(doc,dialog,request,dismiss);
    showMaintenance(doc,dialog,request,dismiss,state,params);
    showChanges(doc,dialog,request,state);
}
