import { elements } from "./ui.js";

/** @param {Document} doc @param {HTMLElement} dialog
 * @param {import("./types").Request} request @param {()=>void} dismiss */
export function showAlerts(doc,dialog,request,dismiss) {
    const {el,button} = elements(doc);
    const alerts = el("section");
    alerts.dataset.help = "alerts";
    dialog.append(el("h3","Failure and recovery alerts"),alerts);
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
        const toggle = el("label","Notify on opening and recovery ");
        toggle.append(enabled);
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
        const daily = cadence(" Daily summary (UTC)",rule.daily);
        const weekly = cadence(" Weekly summary (Monday UTC)",rule.weekly);
        const apply = button("Save alerts",async () => {
            if (!threshold.reportValidity()) return;
            try {
                await request("settings/alerts","PUT",{enabled:enabled.checked,threshold:Number(threshold.value),
                    daily:daily.input.checked,weekly:weekly.input.checked,missed:missed.input.checked,
                    resumed:resumed.input.checked});
                dismiss();
            } catch (e) { status.textContent = e.message; }
        });
        alerts.className = "alert-rule";
        if (!rule.configured) alerts.append(el("small","Configure a webhook, Telegram or email in private host settings."));
        alerts.append(toggle,label,missed.label,resumed.label,daily.label,weekly.label,status,apply);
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
