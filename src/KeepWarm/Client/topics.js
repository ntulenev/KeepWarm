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
            "Ran and Passed count recorded slots in your range, excluding maintenance and manual runs. Needs attention is live. Open View runs to see why a check failed or missed two slots."),
        step("Explore request activity","#report .timeline",
                "Green means success and pink means failure. Select a time slot to see its runs. An empty chart means no runs are visible in this range."),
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
                "Choose failure to see unsuccessful checks. Use the job, trigger and HTTP status filters to narrow down what happened."),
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
            step("Check delivery","[data-help=alerts]",
                "Choose when to send failure and recovery alerts or daily and weekly summaries. Delivery channels must be configured on the host."),
            step("Review configuration changes","[data-help=audit]",
                "See who changed schedules, maintenance, alerts or retention. Use older changes to page through retained entries.")
        ],
        manage:[
            step("Manage schedules","h2",
                "Bulk actions apply to selected jobs from the filtered list. Maintenance covers their entire portals. Review the results before retrying."),
            step("Transfer jobs","input[type=file]",
                "Import creates paused jobs with new IDs. Export includes full URLs and request bodies for every job, so keep that file private.")
        ],
        incidents:[step("Trace delivery","h2",
            "Follow an opening to the last failure and recovery. Each channel shows the provider’s response. Unknown results are never retried.")],
        report:[step("Compare results","h2","Availability counts completed checks. Compare the mean with p95 to spot occasional slow responses.")],
        range:[step("Choose local dates","h2","Set the start and end in local time. The end is excluded and the start must fall within retained history.")],
        missing:[step("Unavailable details","h2","The record may have expired or the job may have been removed. Close this panel to return to the list.")]
    };
}
