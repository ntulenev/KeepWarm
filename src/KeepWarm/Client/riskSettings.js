import { elements } from "./ui.js";

/** @param {Document} doc @param {import("./types").Request} request
 * @param {()=>void} dismiss */
export function riskSettings(doc,request,dismiss) {
    const {el,button} = elements(doc);
    const section = el("section","","risk-settings");
    const status = el("small","Loading thresholds…");
    status.setAttribute("role","status");
    section.append(el("h3","Upcoming risks"),status);
    request("settings/risks").then(policy => {
        /** @param {string} title @param {number} value @param {number} min @param {number} max */
        function number(title,value,min,max) {
            const label = el("label",title);
            const field = doc.createElement("input");
            field.type = "number"; field.required = true;
            field.min = String(min); field.max = String(max); field.value = String(value);
            label.append(field);
            section.append(label);
            return field;
        }
        status.textContent = "Applies to all portals. These warnings leave uptime and incident rules unchanged.";
        const warning = number("TLS warning (days)",policy.warningDays,2,365);
        const critical = number("TLS urgent (days)",policy.criticalDays,1,364);
        const checks = number("Consecutive slow checks",policy.slowChecks,2,10);
        const error = el("p","","failure");
        error.setAttribute("role","alert");
        const save = button("Save risk thresholds",async () => {
            if (![warning,critical,checks].every(input => input.reportValidity())) return;
            if (Number(critical.value) >= Number(warning.value)) {
                error.textContent = "Set the urgent window below the warning window.";
                return;
            }
            save.disabled = true;
            try {
                await request("settings/risks","PUT",{revision:policy.revision,
                    warningDays:Number(warning.value),criticalDays:Number(critical.value),
                    slowChecks:Number(checks.value)});
                dismiss();
            } catch (e) { error.textContent = e.message; }
            finally { save.disabled = false; }
        });
        section.append(el("small","Slow means at least twice the earlier median and at least 250 ms slower. " +
            "Only scheduled successes without retries count."),save,error);
    }).catch(e => { status.textContent = e.message; });
    return section;
}
