/** @typedef {{label:string, target:string, text:string, sample?:boolean}} Step */

/** @param {string} label @param {string} target @param {string} text @param {boolean} [sample]
 * @returns {Step} */
function step(label,target,text,sample = false) {
    return {label,target,text,sample};
}

/** @param {boolean} readOnly @param {boolean} example */
export function topics(readOnly,example) {
    const sample = step("Try a public health check","#add",
        "A little heat for your sleeping apps. I’m Pip, and I can draft a GitHub status check. You decide when to save it and run it.",true);
    const add = step("Create a schedule","#add",
        "Each job checks one URL on a schedule. Start with a GET to a site you manage, or try my GitHub example.",true);
    const filters = step("Find a job","#filters",
        "Search by name or narrow the list by method, state or outcome. Clear the filters to see the other jobs again.");
    const results = step("Read recent results","#list .job-heading button, #list .empty",
        "Select a job name for its last success, failure streak and recent latency. Choose a mark in its row to inspect one run.");
    return {
        dashboard:[
            ...(readOnly ? [] : [sample]),
            step("Watch the scheduler","#status",
                "The scheduler starts due checks. A delay here means KeepWarm may be running behind, even if the websites are healthy."),
            step("Choose a time range","#windows",
                "Use the last hour for recent changes or seven days for the weekly view. Custom dates use your local time."),
            step("Understand the numbers","#report .metrics",
                "Success rate counts completed checks. Skipped slots are separate. The p95 duration is the time that 95% of completed checks finished within."),
            step("Spot missed checks","#report .warming",
                "Ran and Passed count recorded slots in your range, excluding maintenance and manual runs. Needs attention is live. Choose View runs to inspect a scheduled failure or missed checks."),
            step("Check upcoming risks","#report .risks",
                "Open a job to check TLS expiry and compare response times. A spike can suggest a cold start. These warnings leave uptime and incident counts unchanged."),
            step("Explore request activity","#report .timeline",
                "Green means success and pink means failure. Orange stripes mark gaps in scheduler evidence. Select a time slot to see recorded runs."),
            step("Find notifications","#incidents",
                "Open Incidents for active incidents and notification history. With alerts enabled and a threshold of 3, the third consecutive failure opens an incident. The first success closes it."),
            ...(readOnly ? [] : [step("Configure the service","#settings",
                "Open settings to inspect the scheduler, adjust history retention, configure alerts or plan maintenance.")])
        ],
        jobs:[
            ...(readOnly ? [] : [add]),filters,results,
            step("Compare portals","#portal-report",
                "Compare availability and response times across portals for this time range. Each portal groups related jobs."),
            ...(readOnly ? [] : [step("Work with multiple jobs","#manage-jobs",
                "Open the bulk controls to pause or resume selected jobs, schedule maintenance or transfer schedules.")])
        ],
        history:[
            step("Find failures","#filters [name=outcome]",
                "Choose failure under Any outcome to see individual failed checks, even with alerts off. Open a row for the error. Try 7d if the last hour is empty."),
            step("Inspect a run","#list button.runrow, #list .empty",
                "Open a run to see its timing, response code and diagnostic details. If the list is empty, try a wider time range."),
            step("Check coverage","#report .coverage",
                "Manual and scheduled totals describe the selected range. Partial history means some of that period may be missing."),
            step("Download results","#export-runs",
                "Export a CSV of all matching runs, including records beyond this page. The export follows your filters.")
        ],
        editor:[
            step("Choose an endpoint",".editor .request",example
                ? "This GET reads GitHub’s public status page as JSON. It needs no credentials. Check the URL before sending a request."
                : "Use GET for a read-only check. Only schedule writes against a service you control. Keep credentials out of job fields."),
            step("Set the interval",".editor > .schedule",
                "Ten minutes gives 144 scheduled checks per day. Preview schedule shows upcoming starts and worker capacity without saving. The timeout includes retries."),
            step("Check the response",".editor details",example
                ? "Look for HTTP 200 and status.indicator equal to none. A different indicator fails this check even if the status page itself responds."
                : "By default any 2xx response passes. Require an exact status, text or a JSON value here. Only GET allows retries."),
            step("Review before saving",".editor .actions",
                "Saving paused keeps the schedule off. You can run the saved job once from its details. Enabling starts recurring requests.")
        ],
        job:[
            ...(readOnly ? [] : [step("Test a job once","#run-once",
                "Run now sends a real request, even for a paused job. Check the destination first. The result opens here and the schedule stays as it was.")]),
            step("Check reliability",".detail dl",
                "Compare the last success and failure with the current streak. The interval controls how often a check is due."),
            step("Review past runs",".detail .link",
                "Open the run history for this job to compare results over time.")
        ],
        run:[
            step("Read the outcome",".detail .badge",
                "A successful check passed all expectations. A failed check can still have an HTTP 200 if its content or timing was unexpected."),
            step("Trace the request",".detail dl",
                "Look for the trigger, duration and HTTP status. For a failed run, check the diagnostic before trying again.")
        ],
        settings:[
            step("Keep history","[data-help=retention]",
                "One window applies to every portal. The default is seven days. Shortening it permanently expires older records after confirmation."),
            step("Set risk thresholds",".risk-settings",
                "Set the TLS warning and urgent windows here. To receive a message at each threshold, enable certificate notifications under Failure and recovery alerts. Slow checks stay on the dashboard."),
            step("Set up notifications","[data-help=alerts]",
                "If the switches are disabled, configure email, Telegram or a webhook in private host settings and restart. Turn on Notify on opening and recovery, set the threshold and save."),
            step("Check delivery","[data-help=alerts]",
                "Queued and unconfirmed count messages. For individual failed checks, use Run history. For provider results, close Settings and open Incidents → Notification history."),
            step("Review configuration changes","[data-help=audit]",
                "See who changed schedules, maintenance, alerts or retention. Use older changes to page through retained entries.")
        ],
        manage:[
            step("Manage schedules","h2",
                "Bulk actions apply to selected jobs from the filtered list. Maintenance covers their entire portals. Review the results before retrying."),
            step("Transfer jobs","input[type=file]",
                "Import creates paused jobs with new IDs. Export includes full URLs and request bodies for every job, so keep that file private.")
        ],
        incidents:[
            step("Trace an incident",".incidents h2",
                "Active incidents are still waiting for a successful check. Use View opening or Latest failure to inspect the run. For failures below the threshold, open Run history."),
            step("Trace delivery","[data-help=deliveries]",
                "Notification history shows each provider’s result. Accepted means the provider acknowledged the message. Rejected means it refused it. Unknown means delivery could not be confirmed."),
            step("Find an older notification","[data-help=deliveries]",
                "If a message is missing, close this dialog, widen the time range and clear filters. Open Incidents again. Channel tests and monitoring restarts appear under All portals.")
        ],
        report:[step("Compare results","h2","Availability counts completed checks. Compare the mean with p95 to spot occasional slow responses.")],
        range:[step("Choose local dates","h2","Set the start and end in local time. The end is excluded and the start must fall within retained history.")],
        missing:[step("Unavailable details","h2","The record may have expired or the job may have been removed. Close this panel to return to the list.")]
    };
}
