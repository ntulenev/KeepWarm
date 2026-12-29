import { capacity } from "./capacity.js";
import { elements } from "./ui.js";

/** @param {Document} doc @param {HTMLDialogElement} dialog
 * @param {import("./types").Job[]} jobs
 * @param {import("./types").Command} command @param {import("./types").Request} request
 * @param {(busy:boolean)=>void} busy */
export function manage(doc,dialog,jobs,command,request,busy) {
    const {el,button} = elements(doc);
    const status = el("p");
    status.role = "status";
    dialog.append(el("h2","Manage jobs"),el("small","Select from the filtered list. Maintenance affects entire portals."),status);
    const list = el("div","","batch-list");
    const choices = jobs.map(job => {
        const input = doc.createElement("input");
        input.type = "checkbox";
        const label = el("label",job.name + " · " + job.portal + (job.enabled ? " · Enabled" : " · Paused"));
        label.prepend(input);
        list.append(label);
        return {input,job};
    });
    const all = button("Select all",() => {
        const value = choices.some(c => !c.input.checked);
        choices.forEach(c => c.input.checked = value);
        all.textContent = value ? "Clear selection" : "Select all";
    },"link");
    const delay = doc.createElement("input");
    delay.type = "number"; delay.value = "30"; delay.min = "1"; delay.required = true;
    const label = el("label","Maintenance minutes");
    label.append(delay);
    /** @param {()=>Promise<string>} action */
    async function apply(action) {
        const controls = dialog.querySelectorAll("input,button:not(#pip button)");
        busy(true);
        controls.forEach(c => c.setAttribute("disabled",""));
        status.textContent = "Applying changes…";
        try { status.textContent = await action(); }
        catch (error) { status.textContent = error.message || "Unable to apply changes."; }
        finally {
            busy(false);
            controls.forEach(c => c.removeAttribute("disabled"));
        }
    }
    /** @param {string} verb */
    function run(verb) {
        const selected = choices.filter(c => c.input.checked).map(c => c.job);
        const portals = [...new Set(selected.map(j => j.portal))];
        if (!selected.length) { status.textContent = "Select at least one job."; return; }
        const maintenance = verb === "start" || verb === "end";
        if (verb === "start" && !delay.reportValidity()) return;
        const eligible = selected.filter(j => j.enabled === (verb === "pause"));
        if (!maintenance && !eligible.length) { status.textContent = "No state changes needed."; return; }
        const question = maintenance ? (verb === "start" ? "Start" : "End") +
            " maintenance for all jobs in " + portals.join(", ") + "?" :
            (verb === "pause" ? "Pause " : "Resume ") + eligible.length + " selected jobs?";
        apply(async () => {
            const plan = verb === "resume" ?
                await request("jobs/preview","POST",{ids:eligible.map(j => j.id)}) : null;
            if (!status.isConnected || !confirm((plan ? capacity(plan) + "\n" : "") + question))
                return "No changes made.";
            /** @type {string[]} */
            const failed = [];
            let done = 0;
            if (maintenance) {
                const durationMinutes = verb === "start" ? delay.valueAsNumber : null;
                for (const portal of portals) {
                    try {
                        await request("settings/maintenance","PUT",{portal,durationMinutes});
                        done++;
                    } catch { failed.push(portal); }
                }
            } else {
                for (const job of eligible) {
                    try {
                        const updated = await command("jobs/"+job.id+"/"+verb,"POST",job.revision);
                        if (!updated) { failed.push(job.name); continue; }
                        const choice = choices.find(c => c.job.id === job.id);
                        choice.job = updated;
                        choice.input.parentElement.lastChild.textContent = job.name + " · " + job.portal +
                            (updated.enabled ? " · Enabled" : " · Paused");
                        done++;
                    } catch { failed.push(job.name); }
                }
            }
            return done + " updated." + (failed.length ? " Skipped or failed · " + failed.join(", ") : "");
        });
    }
    const actions = el("div","","actions");
    actions.append(button("Pause selected",()=>run("pause")),button("Resume selected",()=>run("resume")));
    const maintenance = el("div","","actions");
    maintenance.append(button("Start maintenance",()=>run("start")),button("End maintenance",()=>run("end")));
    if (choices.length) dialog.append(all,list,actions,label,maintenance);
    const file = doc.createElement("input");
    file.type = "file"; file.accept = ".json"; file.ariaLabel = "Schedule file";
    const load = button("Import paused",async () => {
        const source = file.files?.[0];
        if (!source) { status.textContent = "Choose a schedule file."; return; }
        if (!confirm("Import as new paused jobs? Existing names will reject the whole file.")) return;
        apply(async () => {
            const data = JSON.parse(await source.text());
            const result = await request("configuration","POST",data);
            return result.imported + " paused jobs imported. Close this window to review.";
        });
    });
    const save = button("Export all jobs",()=>apply(async () => {
        const data = await request("configuration");
        const link = doc.createElement("a");
        link.href = URL.createObjectURL(new Blob([JSON.stringify(data,null,2)],{type:"application/json"}));
        link.download = "keepwarm-jobs.json";
        link.click();
        setTimeout(() => URL.revokeObjectURL(link.href),30000);
        return "Exported all jobs. Store the file privately.";
    }));
    const transfer = el("div","","actions");
    transfer.append(load,save);
    dialog.append(el("h3","Schedule configuration"),el("small",
        "Exports include full URLs, request bodies and response checks. Keep this file private."),file,transfer);
}
