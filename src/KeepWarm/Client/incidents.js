import { time } from "./format.js";
import { elements } from "./ui.js";

/** @param {Document} doc @param {HTMLElement} box @param {import("./types").Request} request
 * @param {URLSearchParams} query @param {(type:string,id:string)=>void} open */
export async function incidents(doc,box,request,query,open) {
    /** @param {string} id */
    const run = id => open("run",id);
    const {el,button} = elements(doc);
    const status = el("p","Loading…");
    status.role = "status";
    const scope = query.get("jobId") ? "Selected job" : query.get("portal") || "All portals";
    box.append(el("h2","Incidents and deliveries"),status);
    try {
        const report = await request("incidents?" + query);
        status.textContent = scope + " · " + time(report.from) + " – " + time(report.to);
        const active = el("section","","active-incidents");
        active.append(el("h3","Active incidents · " + report.active.length));
        for (const entry of report.active) {
            const item = el("article");
            const since = entry.opened ? "Opened " + time(entry.opened) + " · " + entry.durationMinutes + " min" :
                "Opening outside retained history";
            item.append(el("strong",entry.portal + " / " + entry.name),
                el("p",since + " · Awaiting recovery"),el("small","Latest failure " + time(entry.failed) +
                    " · Delivery " + (entry.delivery || "unavailable")));
            const links = el("div","","actions");
            if (entry.opening) links.append(button("View opening",() => run(entry.opening),"link"));
            if (entry.failure) links.append(button("Latest failure",() => run(entry.failure),"link"));
            item.append(links);
            active.append(item);
        }
        const notifications = el("h3","Notification history");
        notifications.dataset.help = "deliveries";
        box.append(active,notifications);
        box.append(el("strong",report.opened + " opened · " + report.recovered + " recovered"));
        if (report.partial) box.append(el("p","Partial history · Check coverage and queued writes."));
        if (!report.total) box.append(el("p","No notifications in this range."));
        if (report.truncated) box.append(el("small","Latest 100 of " + report.total + " · Narrow the range to see older events."));
        /** @type {Record<string,string>} */
        const labels = {opened:"Incident opened",recovered:"Service recovered",test:"Channel test",
            tls_warning:"TLS expiry warning",tls_urgent:"Urgent TLS expiry",
            daily:"Daily digest",weekly:"Weekly digest",missed:"Missed checks",resumed:"Monitoring resumed"};
        /** @type {Record<string,string>} */
        const states = {open:"Open · Waiting for a successful check",superseded:"Superseded · Target or check criteria changed",
            removed:"Job removed",historical:"Historical result",inactive:"No longer active",recovered:"Recovered"};
        for (const entry of report.items) {
            const item = el("article");
            const name = [entry.portal,entry.name].filter(Boolean).join(" / ");
            item.append(el("small",time(entry.time)),el("h3",labels[entry.kind] + (name ? " · " + name : "")));
            if (states[entry.state]) item.append(el("p",states[entry.state]));
            for (const c of entry.channels) {
                const channel = c.channel === "combined" ? "Combined result" : c.channel.toUpperCase();
                const row = el("div","","provider");
                row.append(el("span",channel),el("strong",c.outcome,c.outcome === "accepted" ? "success" : "warning"));
                if (c.attempted) row.append(el("small",time(c.completed || c.attempted)));
                item.append(row);
            }
            const links = el("div","","actions");
            if (entry.opening) links.append(button("Opening run",() => run(entry.opening),"link"));
            if (entry.failure && entry.failure !== entry.opening)
                links.append(button("Last failure",() => run(entry.failure),"link"));
            if (entry.recovery) links.append(button("Recovery run",() => run(entry.recovery),"link"));
            if (entry.kind === "tls_warning" || entry.kind === "tls_urgent")
                links.append(button("View certificate",() => open("job",entry.jobId),"link"));
            else if (!links.childElementCount && entry.jobId)
                links.append(button("View run",() => run(entry.key),"link"));
            item.append(links);
            box.append(item);
        }
        if (report.total) box.append(el("small","Accepted means the provider acknowledged the request. Inbox delivery is unverified."));
    } catch { status.textContent = "Could not load notifications. Close and try again."; }
}
