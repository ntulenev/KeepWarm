import { elements } from "./ui.js";
import { draw } from "./public.js";

/** @typedef {{id:string,name:string,portal:string,selected:boolean,publicName:string,publicPortal:string}} Choice */
/** @typedef {{published:boolean,version:number,jobs:Choice[]}} Settings */
/** @param {Document} doc @param {import("./types").Request} request */
export function publicationControl(doc,request) {
    const {el,button} = elements(doc);
    const path = "settings/dashboard";
    const panel = el("section","","publication");
    const toggle = doc.createElement("input");
    toggle.type = "checkbox";
    toggle.disabled = true;
    const label = el("label","Publish dashboard");
    label.prepend(toggle);
    const link = doc.createElement("a");
    link.href = "/public";
    link.textContent = "Open public dashboard ↗";
    link.target = "_blank";
    link.rel = "noopener";
    link.hidden = true;
    const row = el("div","","switch-row");
    row.append(label,link);
    const message = el("p","Checking publication status…");
    message.setAttribute("role","status");
    const details = doc.createElement("details");
    details.hidden = true;
    const summary = el("summary");
    const list = el("div","","publication-list");
    const preview = button("Preview dashboard",review);
    const changes = el("small");
    const controls = el("div","","switch-row");
    controls.append(preview,changes);
    details.append(summary,el("p","New jobs stay private. Visitors see only the labels you approve."),list,controls);
    const modal = doc.createElement("dialog");
    modal.className = "public-preview";
    modal.ariaLabel = "Visitor preview";
    const back = button("Back to selection",() => modal.close());
    const apply = button("Publish now",save,"primary");
    const actions = el("div","","preview-actions");
    const impact = el("span");
    actions.append(back,impact,apply);
    const surface = el("div");
    const root = surface.attachShadow({mode:"open"});
    for (const href of ["/site.css","/public.css"]) {
        const sheet = doc.createElement("link");
        sheet.rel = "stylesheet";
        sheet.href = href;
        root.append(sheet);
    }
    const display = el("main");
    display.id = "public-dashboard";
    const report = el("div");
    report.id = "report";
    const brand = el("div","KeepWarm","brand");
    const logo = doc.createElement("img");
    logo.src = "/coil.svg";
    logo.alt = "";
    logo.width = logo.height = 40;
    brand.prepend(logo);
    const masthead = el("div","","masthead");
    const updated = el("span");
    updated.id = "updated";
    masthead.append(brand,updated);
    display.append(masthead,report);
    root.append(display);
    modal.append(actions,surface);
    modal.onclose = () => {
        if (modal.open) return;
        report.replaceChildren();
        modal.remove();
    };
    panel.append(el("h3","Public access"),row,message,details);
    /** @type {Settings} */
    let saved;
    /** @type {Choice[]} */
    let jobs = [];
    /** @type {Array<()=>void>} */
    let refreshChecks = [];
    function selection() {
        return jobs.filter(j => j.selected).map(j => ({id:j.id,name:j.publicName,portal:j.publicPortal}));
    }
    function update() {
        for (const check of refreshChecks) check();
        const selected = selection();
        preview.disabled = selected.length === 0;
        const previous = new Set(saved.jobs.filter(j => j.selected && saved.published).map(j => j.id));
        const added = selected.filter(j => !previous.has(j.id)).length;
        summary.textContent = "Choose public jobs · " + selected.length + " of " + jobs.length;
        changes.textContent = added + " added · " + (previous.size-selected.length+added) + " removed";
        impact.textContent = selected.length + " public · " + changes.textContent;
    }
    /** @param {string} title @param {string} value @param {number} limit @param {(text:string)=>void} write */
    function alias(title,value,limit,write) {
        const input = doc.createElement("input");
        input.value = value;
        input.maxLength = limit;
        input.required = true;
        input.oninput = () => write(input.value);
        const field = el("label",title);
        field.append(input);
        return field;
    }
    /** @param {string} portal @param {Choice[]} group */
    function appendGroup(portal,group) {
        const section = el("section");
        const all = doc.createElement("input");
        all.type = "checkbox";
        all.ariaLabel = "Select all in " + portal;
        const heading = el("label",portal,"publication-heading");
        heading.prepend(all);
        section.append(heading);
        all.onchange = () => {
            for (const job of group) job.selected = all.checked;
            update();
        };
        refreshChecks.push(() => {
            all.checked = group.every(job => job.selected);
            all.indeterminate = !all.checked && group.some(job => job.selected);
        });
        for (const job of group) {
            const check = doc.createElement("input");
            check.type = "checkbox";
            const name = el("label",job.name,"publication-choice");
            name.prepend(check);
            const fields = el("div","","publication-labels");
            fields.append(alias("Public name",job.publicName,100,text => job.publicName = text),
                alias("Public portal",job.publicPortal,80,text => job.publicPortal = text));
            check.onchange = () => { job.selected = check.checked; update(); };
            refreshChecks.push(() => {
                check.checked = job.selected;
                fields.hidden = !job.selected;
            });
            section.append(name,fields);
        }
        list.append(section);
    }
    /** @param {Settings} state */
    function render(state) {
        saved = state;
        jobs = state.jobs.map(job => ({...job}));
        refreshChecks = [];
        list.replaceChildren();
        const portals = new Set(jobs.map(job => job.portal));
        for (const portal of portals) appendGroup(portal,jobs.filter(j => j.portal === portal));
        if (!jobs.length) list.append(el("p","No jobs yet. Add a job to include it here."));
        details.hidden = false;
        toggle.disabled = false;
        toggle.checked = state.published;
        link.hidden = !state.published;
        message.textContent = state.published ?
            "Anyone with the link can see the approved services." : "Private. The public page is off.";
        apply.textContent = state.published ? "Save changes" : "Publish now";
        update();
    }
    async function read() {
        try {
            render(await request(path));
        } catch {
            toggle.disabled = true;
            details.hidden = true;
            link.hidden = true;
            message.textContent = "Could not verify access. Reopen Settings to check.";
        }
    }
    /** @param {boolean} value */
    function busy(value) {
        toggle.disabled = apply.disabled = value;
        preview.disabled = value || selection().length === 0;
        summary.inert = value;
        list.inert = value;
    }
    function draft() { return {published:true,version:saved.version,jobs:selection()}; }
    async function review() {
        details.open = true;
        for (const input of Array.from(list.querySelectorAll(".publication-labels:not([hidden]) input"))) {
            if (!/** @type {HTMLInputElement} */(input).reportValidity()) return;
        }
        busy(true);
        try {
            const data = await request(path+"/preview","POST",draft());
            if (!panel.isConnected || !panel.closest('dialog[open]')) return;
            updated.textContent = "Updated " + new Date(data.asOf).toISOString().slice(11,16) +
                " UTC · Refreshes every 30s";
            report.replaceChildren(draw(doc,data));
            panel.append(modal);
            modal.showModal();
            modal.scrollTop = 0;
        } catch (error) {
            message.textContent = error.message + " Check the names or reopen Settings.";
            message.scrollIntoView({block:"nearest"});
        } finally { busy(false); }
    }
    async function save() {
        modal.close();
        await commit(draft());
    }
    /** @param {object} change */
    async function commit(change) {
        busy(true);
        try {
            render(await request(path,"PUT",change));
            details.open = false;
        } catch {
            await read();
            if (!toggle.disabled) message.textContent = "Could not confirm the change. " + message.textContent;
        } finally {
            busy(false);
            toggle.disabled = details.hidden;
        }
    }
    toggle.onchange = async () => {
        toggle.checked = saved.published;
        if (!saved.published) {
            details.open = true;
            if (selection().length) await review();
            else message.textContent = "Choose jobs and preview the page before publishing.";
        } else {
            await commit({published:false,version:saved.version});
        }
    };
    void read();
    return panel;
}
