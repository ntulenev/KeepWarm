import { elements } from "./ui.js";
import { time } from "./format.js";

/** @param {Document} doc @param {HTMLElement} dialog
 * @param {import("./types").Request} request @param {import("./types").State} state */
export function showChanges(doc,dialog,request,state) {
    const {el,button} = elements(doc);
    const changes = el("section","","change-log");
    const older = button("Show configuration changes",async () => {
        try {
            const page = await request("changes" + (older.dataset.before ? "?before=" + older.dataset.before : ""));
            for (const item of page.items) {
                const name = state.jobs.find(j => j.id === item.jobId)?.name || item.jobId;
                changes.append(el("small",time(item.changed) + " · " + item.actor),
                    el("div",item.action + " · " +
                        (item.detail || name + " · revision " + item.revision)));
            }
            older.hidden = !page.before;
            older.dataset.before = page.before;
            older.textContent = "Older changes";
            if (!page.items.length) changes.append(el("small","No retained schedule changes"));
        } catch (e) { changes.textContent = e.message; }
    });
    older.dataset.help = "audit";
    dialog.append(el("h3","Change log"),changes,older);
}
