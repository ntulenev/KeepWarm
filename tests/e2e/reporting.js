import assert from "node:assert/strict";
import { request } from "@playwright/test";
import { provision } from "./server.js";

// Only this disposable benchmark cluster loads pg_stat_statements.
const baseline = process.argv[2];
const samples = 40;
const slots = 7 * 24 * 6;
const app = await provision({statistics:true,publish:baseline});
const client = await request.newContext({ignoreHTTPSErrors:true,baseURL:app.url,
    extraHTTPHeaders:{Authorization:"Bearer " + app.reader}});

async function json(response) {
    assert.equal(response.status(),200);
    const body = await response.text();
    await response.dispose();
    return JSON.parse(body.split(/\r?\n/).find(line => line.startsWith("data:"))?.slice(5) || body);
}

const get = async path => json(await client.get("/api/" + path));
async function weekly() {
    const message = await json(await client.post("/mcp",{
        headers:{Accept:"application/json, text/event-stream"},
        data:{jsonrpc:"2.0",id:1,method:"tools/call",params:{name:"weekly_summary",arguments:{}}}}));
    return JSON.parse(message.result.content[0].text);
}

async function measure(operation,run) {
    for (let n=0;n<5;n++) await run();
    app.sql("SELECT pg_stat_statements_reset()");
    const times = [];
    for (let n=0;n<samples;n++) {
        const start = performance.now();
        await run();
        times.push(performance.now()-start);
    }
    times.sort((a,b) => a-b);
    const [calls,blocks,db] = app.sql(`SELECT sum(calls), sum(shared_blks_hit+shared_blks_read),
        sum(total_exec_time) FROM pg_stat_statements
        WHERE query ILIKE '%keepwarm_metrics%' AND query NOT ILIKE '%pg_stat_statements%'
        AND query NOT ILIKE '%DELETE FROM%'`).split("|").map(Number);
    const expected = baseline ? (operation === "History" ? 5 : 4) : (operation === "Dashboard" ? 2 : 1);
    assert.equal(calls,samples * expected,operation + " SQL statement count");
    const p = fraction => times[Math.ceil(samples*fraction)-1].toFixed(2);
    console.log(operation, "statements",calls/samples,"blocks",Math.round(blocks/samples),
        "mean SQL ms",(db/samples).toFixed(2),"p50 ms",p(0.5),"p95 ms",p(0.95));
}

async function publicReads(sites) {
    const visitor = await request.newContext({ignoreHTTPSErrors:true,baseURL:app.url});
    try {
        app.sql("SELECT pg_stat_statements_reset()");
        const reports = await Promise.all(Array.from({length:samples},async () =>
            json(await visitor.get("/public/data"))));
        const first = reports[0];
        assert.equal(first.jobs.length,sites);
        assert(first.jobs.every(job => job.chart.length===24 && job.status==="paused"));
        assert(first.jobs.every(job => job.uptime===96.53));
        for (const report of reports) assert.deepEqual(report,first);
        const calls = Number(app.sql(`SELECT sum(calls) FROM pg_stat_statements
            WHERE query ILIKE '%keepwarm_metrics%' AND query NOT ILIKE '%pg_stat_statements%'
            AND query NOT ILIKE '%DELETE FROM%'`));
        assert.equal(calls,2,"One scheduled health query and one hourly aggregation per burst");
        console.log("Public dashboard",samples,"concurrent reads,",calls,"metric queries total");
    } finally {
        await visitor.dispose();
    }
}

async function exercise(sites) {
    await app.stopHost();
    app.sql(`TRUNCATE keepwarm_metrics CASCADE;
        DELETE FROM keepwarm_jobs;
        INSERT INTO keepwarm_jobs(id,revision,name,description,url,interval_seconds,
            timeout_seconds,enabled,portal)
        SELECT gen_random_uuid(),1,'Site '||n,'Probe','https://fixture.invalid/',600,10,false,
            CASE WHEN n%2=0 THEN 'Shop' ELSE 'Services' END FROM generate_series(1,${sites}) n;
        UPDATE keepwarm_settings SET coverage_start=now()-interval '8 days';
        INSERT INTO keepwarm_metrics(event_id,job_id,revision,event_time,due,started,finished,
            outcome,code,duration_ms,recovery,name,description,method,safe_url,timeout_seconds,portal)
        SELECT gen_random_uuid(),id,1,t+duration,t,t,t+duration,
            CASE WHEN failed THEN 'failure' ELSE 'success' END,CASE WHEN failed THEN 503 ELSE 200 END,
            ms,false,name,description,'GET',url,10,portal
        FROM keepwarm_jobs CROSS JOIN (
            SELECT now()-interval '2 minutes'-n*interval '10 minutes' AS t, n%29=0 AS failed,
                (20+n%600) AS ms,(20+n%600)*interval '1 ms' AS duration
            FROM generate_series(0,${slots-1}) n
        ) samples ORDER BY t;
        ANALYZE keepwarm_metrics`);
    if (!baseline) app.sql(`UPDATE keepwarm_settings SET dashboard_published=true;
        INSERT INTO keepwarm_dashboard_jobs(job_id,public_name,public_portal)
        SELECT id,name,portal FROM keepwarm_jobs`);
    await app.start();
    console.log(sites,"sites,",sites*slots,"events");
    const dashboard = () => get("dashboard?window=7d");
    const data = await dashboard();
    assert.equal(data.totals.scheduled,sites*slots);
    if (!baseline) {
        assert.equal(data.warming.slots.eligible,sites*slots);
        assert.equal(data.warming.slots.executionRate,100);
        assert.equal(data.warming.slots.succeeded,data.totals.success);
        assert.equal(data.warming.jobs.length,sites);
        assert(data.warming.jobs.every(j => j.risk.baselineMs > 0 && !j.risk.degraded));
    }
    assert.equal(data.totals.failed,sites*Math.ceil(slots/29));
    assert.equal(data.jobs.length,sites);
    assert(data.jobs.every(j => j.marks.length===20 && j.streak===1));
    for (const key of ["success","failed","skipped"])
        assert.equal(data.chart.reduce((sum,b) => sum+b[key],0),data.totals[key]);
    const summary = await weekly();
    for (const key of Object.keys(summary.totals)) assert.equal(summary.totals[key],data.totals[key]);
    await measure("Dashboard",dashboard);
    await measure("Jobs",baseline ? dashboard : () => get("catalogue?window=7d"));
    await measure("History",async () => {
        if (baseline) {
            const {from,to} = await dashboard();
            return get("runs?" + new URLSearchParams({from,to}));
        }
        const history = await get("runs?window=7d&includeSummary=true");
        assert.equal(history.items.length,100);
        assert.equal(history.summary.totals.scheduled,sites*slots);
    });
    await measure("MCP weekly",weekly);
    if (!baseline) await publicReads(sites);
    if (!baseline && sites===20) {
        await app.stopHost();
        app.sql("DELETE FROM keepwarm_dashboard_jobs WHERE public_name NOT IN ('Site 1','Site 2')");
        await app.start();
        console.log("2 of 20 approved");
        await publicReads(2);
    }
}

try {
    app.sql("CREATE EXTENSION pg_stat_statements");
    for (const sites of [10,20]) await exercise(sites);
} finally {
    await client.dispose();
    await app.stop();
}
