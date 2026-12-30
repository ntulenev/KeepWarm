import { elements } from "./ui.js";
import { interval } from "./format.js";

/** @param {Document} doc @param {number[]} intervals @param {HTMLInputElement} threshold */
function timing(doc,intervals,threshold) {
    const {el} = elements(doc);
    const panel = el("div","","alert-timing");
    const cadence = doc.createElement("select");
    cadence.ariaLabel = "Preview job interval";
    for (const seconds of intervals) cadence.add(new Option("Every " + interval(seconds),String(seconds)));
    if (intervals.length > 1) {
        const label = el("label","Preview interval");
        label.append(cadence);
        panel.append(label);
    }
    const estimate = el("small");
    estimate.role = "status";
    panel.append(estimate,el("small","Estimates assume scheduled checks only. Manual results also count. " +
        "Skips and maintenance can delay the alert."));
    function update() {
        const count = threshold.valueAsNumber;
        const seconds = Number(cadence.value);
        if (!threshold.validity.valid) estimate.textContent = "Choose 1 to 100 consecutive failures.";
        else if (!seconds) estimate.textContent = "Enable a job to preview alert timing.";
        else {
            const start = count === 1 ? "0" : interval((count-1)*seconds);
            estimate.textContent = "With alerts on, checks every " + interval(seconds) + " would trigger an alert " +
                "about " + start + " to " + interval(count*seconds) + " after an outage begins.";
        }
    }
    threshold.oninput = cadence.onchange = update;
    update();
    return panel;
}

/** @param {Document} doc @param {HTMLInputElement} weekly @param {HTMLInputElement} days
 * @param {number} savedDays @param {boolean} savedWeekly */
function weeklyCoverage(doc,weekly,days,savedDays,savedWeekly) {
    const {el} = elements(doc);
    const warning = "Weekly summaries may miss the start of Monday. Keep at least 8 days for a full UTC week.";
    const note = el("small",warning,"retention-note");
    note.role = "status";
    const preview = el("p",warning,"retention-note");
    preview.role = "status";
    days.parentElement.after(preview);
    function update() {
        note.hidden = !weekly.checked || savedDays >= 8;
        preview.hidden = !savedWeekly || !days.validity.valid || days.valueAsNumber >= 8;
    }
    weekly.onchange = days.oninput = update;
    update();
    return note;
}

/** @param {Document} doc @param {HTMLElement} dialog
 * @param {import("./types").Request} request @param {()=>void} dismiss
 * @param {HTMLInputElement} days @param {number} savedDays */
export function showAlerts(doc,dialog,request,dismiss,days,savedDays) {
    const {el,button} = elements(doc);
    const alerts = el("section");
    alerts.dataset.help = "alerts";
    dialog.append(alerts);
    request("settings/alerts").then(rule => {
        const status = el("p",rule.pending + " queued · " + rule.failed + " unconfirmed");
        const label = el("label","Consecutive failures");
        const threshold = doc.createElement("input");
        threshold.type = "number"; threshold.min = "1"; threshold.max = "100"; threshold.required = true;
        threshold.value = String(rule.threshold);
        label.append(threshold);
        const enabled = doc.createElement("input");
        enabled.type = "checkbox"; enabled.checked = rule.enabled;
        enabled.disabled = !rule.configured && !rule.enabled;
        const toggle = el("label","Notify on opening and recovery");
        toggle.prepend(enabled);
        /** @param {string} title @param {boolean} checked */
        function cadence(title, checked) {
            const label = el("label",title);
            const input = doc.createElement("input");
            input.type = "checkbox"; input.checked = checked;
            input.disabled = !rule.configured && !checked;
            label.prepend(input);
            return {label,input};
        }
        const missed = cadence(" Notify after two consecutive missed slots",rule.missed);
        const resumed = cadence(" Notify when monitoring resumes after a gap",rule.resumed);
        const certificates = cadence(" Notify when TLS certificates approach expiry",rule.certificates);
        const daily = cadence(" Daily summary (UTC)",rule.daily);
        const weekly = cadence(" Weekly summary (Monday UTC)",rule.weekly);
        const apply = button("Save alerts",async () => {
            if (!threshold.reportValidity()) return;
            try {
                await request("settings/alerts","PUT",{enabled:enabled.checked,threshold:Number(threshold.value),
                    daily:daily.input.checked,weekly:weekly.input.checked,certificates:certificates.input.checked,
                    missed:missed.input.checked,
                    resumed:resumed.input.checked});
                dismiss();
            } catch (e) { status.textContent = e.message; }
        });
        alerts.className = "alert-rule";
        if (!rule.configured) alerts.append(el("small","Configure a webhook, Telegram or email in private host settings."));
        alerts.append(toggle,label,timing(doc,rule.intervals,threshold),missed.label,resumed.label,
            certificates.label,el("small","Uses the TLS windows in Upcoming risks. Each job gets at most one " +
                "warning and one urgent notice per verified expiry. Check delivery in Incidents."),
            daily.label,weekly.label,weeklyCoverage(doc,weekly.input,days,savedDays,rule.weekly),status,apply);
        if (rule.channels?.length) {
            const channel = doc.createElement("select");
            channel.ariaLabel = "Notification channel";
            channel.add(new Option("Select a channel",""));
            for (const name of rule.channels) channel.add(new Option(name.toUpperCase(),name));
            const result = el("p");
            result.role = "status";
            const send = button("Send test",async () => {
                const target = channel.value;
                if (!target || !confirm("Send one KeepWarm test to " + target.toUpperCase() + "?")) return;
                send.disabled = channel.disabled = true;
                result.textContent = "Sending…";
                try {
                    const reply = await request("settings/notifications/test","POST",{channel:target,confirmed:true});
                    result.textContent = target.toUpperCase() + " · " + reply.outcome;
                } catch { result.textContent = "Outcome unknown. Check Incidents before sending another test."; }
                finally { send.disabled = channel.disabled = false; }
            });
            send.disabled = true;
            channel.onchange = () => { send.disabled = !channel.value; };
            const actions = el("div","","actions");
            actions.append(channel,send);
            alerts.after(el("h3","Test notification"),actions,result);
        }
    }).catch(() => alerts.append(el("p","Alert settings unavailable")));
}
