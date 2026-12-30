import { diagnostic, interval, ms, time } from "./format.js";
import { label, reason, elapsed } from "./warming.js";
import { riskFields } from "./risks.js";
import { elements } from "./ui.js";
/** @typedef {import("./types").State} State */
/** @typedef {import("./types").EventRow} Run */
/** @typedef {import("./types").Job} Job */

/** @param {Document} doc @param {(type:string,id:string)=>void} open
 * @param {(query:Record<string,string>)=>void} history */
export function createViews(doc, open, history) {
    const {el,button,badge,field,hint} = elements(doc);
    /** @param {State} state */
    function metrics(state) {
        const {totals:t} = state;
        const strip = el("section","","metrics");
        const values = [
            ["Jobs", state.jobs.length, state.jobs.filter(j => j.enabled).length + " enabled"],
            ["Completed runs",t.success+t.failed,t.running + " running"],
            ["Success rate",t.rate == null ? "—" : t.rate.toFixed(1) + "%",t.failed + " failed"],
            ["Avg duration",ms(t.average),"p95  " + ms(t.p95)],
            ["Skipped", t.skipped, t.cancelled + " cancelled"]
        ];
        for (const [label,value,detail] of values) {
            const cell = el("div");
            cell.append(el("small",String(label)),el("strong",String(value)),el("small",String(detail)));
            strip.append(cell);
        }
        return strip;
    }
    /** @param {import("./types").Monitoring} tracking @param {boolean} expanded */
    function monitoring(tracking,expanded) {
        const {percentage,gaps,from,to} = tracking;
        const line = el("div","","monitoring");
        const value = gaps.length && percentage === 100 ? ">99.99" : percentage;
        line.append(el("strong","Monitoring coverage · " + value + "%"),
            hint("coverage-help","monitoring coverage",
                "Coverage measures how long KeepWarm could verify scheduler activity. " +
                "Orange stripes mark gaps. A gap alone does not mean your site was down."),
            el("small",time(from) + " – " + time(to)));
        if (!gaps.length) return line;

        const details = doc.createElement("details");
        details.open = expanded;
        details.append(el("summary",gaps.length === 1 ? "1 monitoring gap" : gaps.length + " monitoring gaps"));
        details.append(el("small","Stripes mark gaps in monitoring. Uptime uses recorded checks only."));
        const explanation = {
            restart:"KeepWarm restarted after a clean shutdown.",
            unclean:"KeepWarm restarted without a recorded shutdown. The gap starts at the last heartbeat.",
            heartbeat:"The scheduler heartbeat was delayed or could not be saved.",
            pending:"Waiting for a new scheduler heartbeat.",
            unknown:"No scheduler heartbeat was recorded during this period."
        };
        for (const gap of gaps) {
            const seconds = Math.max(1,Math.round((Date.parse(gap.to)-Date.parse(gap.from))/1000));
            const length = seconds >= 60 ? Math.round(seconds/6)/10 + " min" : seconds + " s";
            const entry = el("div","","gap-entry");
            entry.append(el("strong",time(gap.from) + " – " + time(gap.to) + " · " +
                (gap.estimated ? "Estimated " : "") + length),el("span",explanation[gap.cause]));
            const jobs = gap.affected;
            if (jobs?.length) {
                entry.append(el("small","Potentially affected at the time of recovery · " +
                    "These slots do not count as failures."));
                for (const job of jobs) {
                    entry.append(el("div",job.portal + " / " + job.name + " · " +
                        job.count + (job.count === 1 ? " check" : " checks") + " · First due " + time(job.first)));
                }
            } else {
                entry.append(el("small",jobs ? "No checks were due outside known maintenance." :
                    "Schedule details unavailable for this period."));
            }
            details.append(entry);
        }
        line.append(details);
        return line;
    }
    /** @param {State} state */
    function timeline(state) {
        const area = el("section","","timeline");
        const header = el("div","","line");
        header.append(el("h2","Request activity"),el("span","✓ Success","success"),
            el("span","× Failed","failure"),el("span","– Skipped","muted"),
            el("span","Monitoring gap","gap-key"));
        const plot = el("div","","plot");
        const peak = Math.max(1,...state.chart.map(b => b.success + b.failed + b.skipped));
        const gaps = state.completeness.monitoring?.gaps ?? [];
        let index = 0;
        for (const b of state.chart) {
            const cell = button("",() => history({ from:b.start, to:b.end }));
            cell.title = time(b.start) + " – " + time(b.end) + " · " +
                b.success + " successful · " + b.failed + " failed · " + b.skipped + " skipped";
            while (index < gaps.length && Date.parse(gaps[index].to) <= Date.parse(b.start)) index++;
            if (index < gaps.length && Date.parse(gaps[index].from) < Date.parse(b.end)) {
                cell.classList.add("interrupted");
                cell.title += " · Monitoring gap";
            }
            cell.setAttribute("aria-label",cell.title);
            let y = 100;
            const svg = doc.createElementNS("http://www.w3.org/2000/svg","svg");
            svg.setAttribute("viewBox","0 0 10 100");
            svg.setAttribute("preserveAspectRatio","none");
            for (const [count,color] of [[b.success,"ok"],[b.failed,"bad"],[b.skipped,"muted"]]) {
                const rect = doc.createElementNS("http://www.w3.org/2000/svg","rect");
                const height = 96*Number(count)/peak;
                y -= height;
                rect.setAttribute("y",String(y));
                rect.setAttribute("width","10");
                rect.setAttribute("height",String(height));
                rect.setAttribute("fill","var(--" + color + ")");
                svg.append(rect);
            }
            cell.append(svg);
            plot.append(cell);
        }
        if (!state.totals.success && !state.totals.failed && !state.totals.skipped)
            plot.append(el("small",state.jobs.length && state.jobs.every(job => !job.enabled)
                ? "No activity · All jobs are paused" : "No recorded activity in this range","quiet"));
        const axis = el("div","","axis");
        axis.append(el("small",time(state.from)),el("small",time(state.to)));
        area.append(header,plot,axis);
        return area;
    }
    /** @param {Job[]} jobs @param {Set<string>} arrivals
     * @param {import("./types").Warming} warming */
    function catalogue(jobs, arrivals, warming) {
        const checks = new Map(warming.jobs.map(j => [j.id,j]));
        const list = el("section","","rows");
        const header = el("div","","jobrow rowhead");
        for (const text of ["Job / Request","Interval","Last result","Last 20","Next due",""])
            header.append(el("span",text));
        list.append(header);
        for (const j of jobs) {
            const row = el("article","","jobrow");
            const summary = el("div");
            const name = button(j.name,() => open("job",j.id),"link");
            name.dataset.focus = j.id;
            const heading = el("div","","job-heading");
            heading.append(name,el("small",j.portal));
            summary.append(heading);
            const target = el("div","","target");
            target.append(el("b",j.method),el("code",j.url));
            target.title = j.url;
            summary.append(target);
            const latest = el("div","","latest");
            latest.append(badge(j.latest));
            if (j.latest) {
                const when = el("small",time(j.latest.finish));
                when.append(el("span"," · " + ms(j.latest.durationMs),"duration"));
                latest.append(when);
            }
            const recent = el("div","","marks");
            if (!j.marks.length) recent.append(el("small","No recent data"));
            for (const run of [...j.marks].reverse()) {
                const point = button(run.outcome === "success" ? "✓" : run.outcome === "failure" ? "×" : "–",
                    () => open("run",run.id),run.outcome + (arrivals.has(run.id) ? " fresh" : ""));
                point.title = time(run.time) + " · " + run.outcome + " " + (run.code || "");
                point.setAttribute("aria-label",point.title);
                point.dataset.focus = run.id;
                recent.append(point);
            }
            const next = el("div",j.enabled ? time(j.next) : "Paused",j.enabled ? "next-due" : "paused");
            const check = checks.get(j.id);
            if (check && j.enabled) {
                const signal = el("small",label(check),"signal " + check.state);
                signal.title = reason(check);
                next.append(signal);
            }
            if (j.active) next.append(button("Running",() => open("run",j.active.id),"running link"));
            const more = button("•••",() => open("job",j.id),"more");
            more.setAttribute("aria-label","Actions for " + j.name);
            more.dataset.focus = "more" + j.id;
            row.append(summary,el("span",interval(j.intervalSeconds),"interval"),latest,recent,next,more);
            list.append(row);
        }
        return list;
    }
    /** @param {Run[]} runs */
    function historyList(runs) {
        const list = el("section","","rows");
        const head = el("div","","runrow rowhead");
        for (const text of ["Job / Trigger","Started / Slot","Method","Result","Duration","Diagnostic"])
            head.append(el("span",text));
        list.append(head);
        for (const run of runs) {
            const row = button("",() => open("run",run.id),"runrow");
            row.dataset.focus = run.id;
            const name = el("span",run.name);
            name.append(el("small",run.trigger + (run.removed ? " · Removed" : "")));
            row.append(name,el("span",time(run.start || run.due)),el("code",run.method),
                badge(run),el("span",ms(run.durationMs)),el("small",diagnostic(run)));
            list.append(row);
        }
        return list;
    }
    /** @param {Run} run */
    function runDetail(run) {
        const box = el("div","","detail");
        const table = el("dl");
        box.append(el("small","RUN DETAILS" + (run.removed ? " · Removed" : "")),
            el("h2",run.name),badge(run),el("p",run.description),el("code",run.method + " " + run.url));
        field(table,"Portal",run.portal);
        field(table,"Trigger",run.trigger);
        field(table,"Scheduled UTC",time(run.due,true));
        field(table,"Started UTC",time(run.start,true));
        field(table,"Finished UTC",time(run.finish,true));
        field(table,"Duration",ms(run.durationMs));
        field(table,"HTTP status",run.code);
        if (run.retries) field(table,"Retries",run.retries);
        field(table,"Timeout",run.timeoutSeconds + " s");
        if (run.error) field(table,"Diagnostic",run.error + " · " + diagnostic(run));
        field(table,"Revision",run.revision);
        field(table,"Job ID",run.jobId);
        field(table,"Run ID",run.id);
        box.append(table);
        return box;
    }
    /** @param {State} state */
    function jobDetail(state) {
        const j = state.jobs[0];
        const box = el("div","","detail");
        const table = el("dl");
        box.append(el("small","JOB DETAILS · REVISION " + j.revision),el("h2",j.name),
            badge(j.latest),el("p",j.description),el("code",j.method + " " + j.url));
        if (j.active) box.append(button("Running",() => open("run",j.active.id),"link running"));
        field(table,"Portal",j.portal);
        field(table,"Interval",interval(j.intervalSeconds));
        field(table,"Timeout",j.timeoutSeconds + " s");
        field(table,"Next due UTC",j.enabled ? time(j.next,true) : "Paused");
        const check = state.warming.jobs[0];
        if (check) {
            field(table,"Schedule",check.reason ? label(check) + " · " + reason(check) : label(check));
            field(table,"Scheduled attempt UTC",time(check.lastAttempt,true));
            field(table,"Scheduled success UTC",time(check.lastSuccess,true));
            field(table,"Since scheduled success",elapsed(state.now,check.lastSuccess));
            field(table,"Consecutive misses",check.missed);
            if (check.risk) riskFields(doc,table,check.risk);
        }
        field(table,"Last success UTC",time(j.success,true));
        field(table,"Last failure UTC",time(j.failure,true));
        field(table,"Failure streak",j.streak);
        if (j.healthSince > 1) field(table,"Comparable results","From revision " + j.healthSince);
        const trend = el("div","","trend");
        const samples = [...j.marks].reverse().filter(r => r.durationMs != null);
        const peak = Math.max(1,...samples.map(r => r.durationMs));
        for (const r of samples) {
            const bar = button("",() => open("run",r.id),r.outcome);
            const gauge = doc.createElement("meter");
            gauge.max = peak;
            gauge.value = r.durationMs;
            bar.title = time(r.finish) + " · " + ms(r.durationMs);
            bar.setAttribute("aria-label",bar.title);
            bar.append(gauge);
            trend.append(bar);
        }
        box.append(table,metrics(state),el("h3","Recent latency"),
            samples.length ? trend : el("small","No recent data"),
            button("View run history",() => history({jobId:j.id}),"link"));
        return box;
    }
    return {metrics,monitoring,timeline,catalogue,historyList,jobDetail,runDetail};
}
