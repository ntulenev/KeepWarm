import { elements } from "./ui.js";

/** @typedef {{starts:string,ends:string}} WindowRange */
/** @typedef {{revision:number,enabled:boolean,frequency:string,days:string[],localTime:string,zone:string,
 * durationMinutes:number,announce:boolean,skipped:string|null,upcoming:WindowRange[]}} Rule */

/** @param {WindowRange} window */
export function range(window) {
    /** @param {string} value */
    const utc = value => new Date(value).toISOString().slice(0,16).replace("T"," ");
    return utc(window.starts) + " – " + utc(window.ends) + " UTC";
}

/** @param {Document} doc @param {import("./types").Request} request @param {()=>void} dismiss
 * @param {string} portal @param {Rule|undefined} current @param {number} now @param {boolean} vacant */
export function recurring(doc,request,dismiss,portal,current,now,vacant) {
    const {el,button} = elements(doc);
    const box = doc.createElement("details");
    box.append(el("summary","Recurring maintenance" + (current ? current.enabled ? " · On" : " · Off" : "")));
    const output = el("div","","occurrences");
    output.role = "status";
    const settings = ruleFields(doc,current);
    const preview = button("Preview next five",review);
    const save = button("Save schedule",commit,"primary");
    const actions = el("div","","actions");
    const path = "settings/maintenance/";
    const pending = current?.skipped && Date.parse(current.skipped) + current.durationMinutes*60000 > now;
    if (vacant && current) {
        box.open = true;
        box.append(el("p",current.days.join(", ") + " · " + current.localTime + " · " + current.zone + " · " + current.durationMinutes + " min"));
        if (current.enabled) {
            if (current.upcoming.length) box.append(el("p","Next · " + range(current.upcoming[0])));
            const disable = button("Disable schedule",async () => {
                if (!confirm("Disable recurring maintenance for " + portal + "?" +
                    (pending ? " This clears the skipped start." : ""))) return;
                disable.disabled = true;
                try {
                    await request(path+"series","PUT",{...settings.draft(portal),enabled:false});
                    dismiss();
                } catch (e) { output.textContent = e.message; disable.disabled = false; }
            });
            box.append(disable,output);
        }
        return box;
    }
    if (pending) box.append(el("p","Skipped start · " + new Date(current.skipped).toUTCString()));
    if (current?.enabled && !pending && current.upcoming.length) {
        const start = current.upcoming[0].starts;
        const skip = button("Skip next",async () => {
            if (!confirm("Skip " + range(current.upcoming[0]) + " for " + portal + "?")) return;
            skip.disabled = true;
            try {
                await request(path+"skip","POST",{portal,revision:current.revision,start});
                dismiss();
            } catch (e) { output.textContent = e.message; skip.disabled = false; }
        });
        box.append(el("p","Next · " + range(current.upcoming[0])),skip);
    }
    let generation = 0;
    settings.panel.oninput = () => {
        generation++;
        output.replaceChildren();
        save.disabled = true;
    };
    async function review() {
        const ticket = ++generation;
        save.disabled = true;
        if (!settings.valid()) return;
        try {
            /** @type {Rule} */
            const result = await request(path+"preview","POST",settings.draft(portal));
            if (generation !== ticket) return;
            output.replaceChildren(el("strong",result.enabled ? "Next five starts" : "Preview only · Schedule off"));
            for (const w of result.upcoming) output.append(el("div",range(w)));
            if (result.announce && result.enabled) output.append(el("p",
                "Public services will show the next announced window. Only approved names and UTC times appear."));
            if (pending) output.append(el("p","Replacing the rule will clear the skipped start."));
            save.disabled = false;
        } catch (e) { if (generation === ticket) output.textContent = e.message; }
    }
    async function commit() {
        if (save.disabled) return;
        const data = settings.draft(portal);
        if (!confirm("Save " + (data.enabled ? "enabled" : "disabled") + " schedule for " + portal + "?" +
            (data.announce && data.enabled ? " Announce times for approved public services." : "") +
            (pending ? " Clear the skipped start." : ""))) return;
        save.disabled = true;
        try {
            await request(path+"series","PUT",data);
            dismiss();
        } catch (e) { output.textContent = e.message; }
    }
    save.disabled = true;
    actions.append(preview,save);
    box.append(settings.panel,el("p","Missing local starts are skipped. Repeated starts run once, at the earlier time."),
        output,actions);
    return box;
}

/** @param {Document} doc @param {Rule|undefined} current */
function ruleFields(doc,current) {
    const {el} = elements(doc);
    const panel = el("div");
    const fields = el("div","","calendar-fields");
    /** @param {string} title @param {string} type @param {string} value */
    function field(title,type,value) {
        const input = doc.createElement("input");
        input.type = type; input.value = value; input.required = true;
        const label = el("label",title);
        label.append(input);
        fields.append(label);
        return input;
    }
    /** @param {HTMLElement} group @param {string} title @param {boolean} checked */
    function check(group,title,checked) {
        const input = doc.createElement("input");
        input.type = "checkbox"; input.checked = checked;
        const label = el("label","","publication-choice");
        label.append(input,title);
        group.append(label);
        return input;
    }
    const frequency = doc.createElement("select");
    frequency.add(new Option("Daily","daily"));
    frequency.add(new Option("Weekly","weekly"));
    frequency.value = current?.frequency ?? "daily";
    const repeat = el("label","Repeat");
    repeat.append(frequency);
    fields.append(repeat);
    const start = field("Local start","time",current?.localTime ?? "02:00");
    const zone = field("IANA time zone","text",current?.zone ?? Intl.DateTimeFormat().resolvedOptions().timeZone ?? "UTC");
    const duration = field("Duration in minutes","number",String(current?.durationMinutes ?? 30));
    duration.min = "1"; duration.max = "1439";
    const week = el("div","","actions");
    const days = ["Monday","Tuesday","Wednesday","Thursday","Friday","Saturday","Sunday"]
        .map(day => ({day,input:check(week,day,current?.frequency === "weekly" && current.days.includes(day))}));
    const toggle = () => { week.hidden = frequency.value !== "weekly"; };
    frequency.onchange = toggle;
    toggle();
    panel.append(fields,week);
    const enabled = check(panel,"Enable schedule",current?.enabled ?? true);
    const announce = check(panel,"Announce recurring windows for public services",current?.announce ?? false);
    return {
        panel,
        valid:() => [start,zone,duration].every(f => f.reportValidity()),
        /** @param {string} portal */
        draft:portal => ({portal,revision:current?.revision,frequency:frequency.value,localTime:start.value,
            days:week.hidden ? [] : days.filter(d => d.input.checked).map(d => d.day),zone:zone.value.trim(),
            durationMinutes:duration.valueAsNumber,enabled:enabled.checked,announce:announce.checked})
    };
}
