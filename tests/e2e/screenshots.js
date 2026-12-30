import { readFileSync } from "node:fs";
import { chromium } from "@playwright/test";
import { provision } from "./server.js";
import { strict as assert } from "node:assert";

// Generate the README illustrations with disposable .test destinations and sample data.
const app = await provision();
const browser = await chromium.launch();
try {
    await app.stopHost();
    app.sql(`INSERT INTO keepwarm_jobs(id,revision,name,description,url,interval_seconds,
        timeout_seconds,enabled,portal)
        SELECT gen_random_uuid(),1,title,purpose,'https://'||host||'.example.test/'||path,
            cadence,10,active,portal FROM (VALUES
        ('Catalog search','Keep search suggestions ready for shoppers.','search','health',300,true,'Storefront'),
        ('Checkout','Check availability before accepting orders.','checkout','ready',300,true,'Storefront'),
        ('Product images','Check the media service before peak traffic.','media','health',600,true,'Storefront'),
        ('Order tracking','Check the delivery status service.','orders','status',300,true,'Operations'),
        ('Inventory sync','Monitor the warehouse integration.','stock','ready',600,true,'Operations'),
        ('Daily reports','Prepare reports for the operations team.','reports','health',3600,false,'Analytics')
        ) AS sample(title,purpose,host,path,cadence,active,portal);
        UPDATE keepwarm_settings SET coverage_start=now()-interval '10 days',alerts_enabled=true,failure_threshold=2;
        UPDATE keepwarm_checkpoint SET since=now()-interval '10 days', observed=now(), stopped=false;
        INSERT INTO keepwarm_interruptions(started,resumed,estimated,cause,schedules)
            SELECT now()-interval '40 minutes',now()-interval '32 minutes',true,'unclean',
                jsonb_agg(jsonb_build_object('job',id,'name',name,'portal',portal,'interval',interval_seconds,
                    'first',now()-slot*interval '1 minute'-(length(name)+6)*interval '1 second',
                    'count',CASE WHEN name='Checkout' THEN 2 ELSE 1 END) ORDER BY name)
            FROM keepwarm_jobs JOIN (VALUES ('Checkout',37),('Catalog search',36),
                ('Inventory sync',34),('Order tracking',35),('Product images',33)) AS due(title,slot)
                ON name=title;
        WITH sample AS (
            SELECT j.*,slot,now()-slot*interval '1 minute'-offset_s*interval '1 second' AS t,
                CASE WHEN name='Order tracking' AND slot=0 THEN 1460
                    ELSE (slot*17+offset_s*7)%180+18 END AS duration,
                ((name='Checkout' AND slot IN (2,7,12)) OR
                 (name='Inventory sync' AND slot IN (14,24)) OR
                 (name='Catalog search' AND slot=21)) AS failed
            FROM keepwarm_jobs j CROSS JOIN LATERAL
                generate_series(0,59) slot CROSS JOIN LATERAL
                (SELECT length(j.name)+5 AS offset_s) seconds
            WHERE enabled AND slot NOT BETWEEN 32 AND 39 AND (slot % (interval_seconds/60)) = CASE name
                WHEN 'Checkout' THEN 2 WHEN 'Inventory sync' THEN 4 WHEN 'Catalog search' THEN 1
                WHEN 'Product images' THEN 3 ELSE 0 END
        )
        INSERT INTO keepwarm_metrics(event_id,job_id,revision,event_time,due,started,finished,
            outcome,code,duration_ms,reason,recovery,name,description,method,safe_url,timeout_seconds,portal)
        SELECT gen_random_uuid(),id,revision,t,t-interval '1 second',t-duration*interval '1 millisecond',
            t,CASE WHEN failed THEN 'failure' ELSE 'success' END,CASE WHEN failed THEN 503 ELSE 200 END,
            duration,CASE WHEN failed THEN 'http' END,
            (name='Catalog search' AND slot=16 OR name='Inventory sync' AND slot=4),
            name,description,method,url,timeout_seconds,portal FROM sample ORDER BY t;
        UPDATE keepwarm_metrics SET certificate_expires=now()+
            CASE WHEN name='Product images' THEN interval '6 days' ELSE interval '82 days' END;
        INSERT INTO keepwarm_tls_events(delivery_key,kind,event_time,job_id,name,portal)
            SELECT 'renewal','tls_urgent',now()-interval '1 minute',id,name,portal
            FROM keepwarm_jobs WHERE name='Product images';
        INSERT INTO keepwarm_receipts(delivery_key,kind,event_time,attempted,channel,outcome,completed)
            SELECT delivery_key,kind,event_time,event_time,channel,'accepted',event_time+interval '2 seconds'
            FROM keepwarm_tls_events CROSS JOIN unnest(ARRAY['webhook','smtp']) AS c(channel);
        UPDATE keepwarm_notifications n SET attempted=m.event_time,delivered=n.kind='recovered'
        FROM keepwarm_metrics m WHERE m.event_id=n.event_id;
        INSERT INTO keepwarm_receipts(delivery_key,kind,event_time,attempted,channel,outcome,completed)
        SELECT n.event_id::text,n.kind,m.event_time,m.event_time,channel,
            CASE WHEN name='Checkout' AND channel='smtp' THEN 'unknown' ELSE 'accepted' END,
            m.event_time+interval '2 seconds'
        FROM keepwarm_notifications n JOIN keepwarm_metrics m USING(event_id)
        CROSS JOIN unnest(ARRAY['webhook','smtp']) AS c(channel);`);
    await app.start();
    const page = await browser.newPage({ignoreHTTPSErrors:true,viewport:{width:1440,height:1330},
        reducedMotion:"reduce",timezoneId:"UTC",locale:"en-GB"});
    page.setDefaultTimeout(75000);
    page.on("pageerror",error => console.warn(error.message));
    page.on("response",response => {
        if (response.status() >= 400) console.warn(response.status(),new URL(response.url()).pathname);
    });
    await page.goto(app.url);
    await page.getByLabel("Login").fill("operator");
    await page.getByLabel("Password",{exact:true}).fill(app.password);
    await page.getByRole("button",{name:"Open dashboard"}).click();
    await page.getByText("Scheduler active").waitFor();
    console.log("Published dashboard loaded");
    const version = readFileSync("src/Directory.Build.props","utf8").match(/<Version>([^<]+)<\/Version>/)[1];
    assert.equal(await page.locator("#release").textContent(),"KeepWarm v" + version);
    const save = async name => {
        if (process.argv.length>2 && !process.argv.slice(2).includes(name)) return;
        await page.mouse.move(0,0);
        console.log("Capturing", name);
        await page.screenshot({path:"docs/screenshots/"+name+".png",animations:"disabled"});
    };
    const guide = page.getByRole("complementary",{name:"Pip’s guide"});
    await guide.getByLabel("Guide topic").selectOption({label:"Explore request activity"});
    await guide.locator("img").evaluate(img => img.decode());
    await save("pip");
    await guide.getByLabel("Guide topic").selectOption({label:"Try a public health check"});
    await guide.getByRole("button",{name:"Try GitHub Status"}).click();
    await guide.getByLabel("Guide topic").selectOption({label:"Check the response"});
    await page.locator(".editor details[open]").waitFor();
    await save("example");
    await guide.getByRole("button",{name:"Close guide"}).click();
    await page.getByRole("button",{name:"Close",exact:true}).click();
    await page.locator("#console > #pip").waitFor();
    await page.locator(".monitoring summary").click();
    const bottom = await page.locator("#list").evaluate(list => list.getBoundingClientRect().bottom + scrollY);
    await page.setViewportSize({width:1440,height:Math.ceil(bottom)+120});
    await save("dashboard");
    await page.setViewportSize({width:1440,height:1330});
    await page.getByRole("button",{name:"Incidents",exact:true}).click();
    await page.locator(".incidents .provider").first().waitFor();
    await page.locator("dialog .pip-open").click();
    await page.getByLabel("Guide topic").selectOption({label:"Trace delivery"});
    await save("pip-deliveries");
    await guide.getByRole("button",{name:"Close guide"}).click();
    await save("incidents");
    await page.keyboard.press("Escape");
    await page.getByRole("button",{name:"Checkout",exact:true}).click();
    await page.getByText("Failure streak").waitFor();
    await save("job");
    await page.keyboard.press("Escape");
    await page.getByRole("link",{name:"Run history"}).click();
    await page.getByLabel("Any outcome").selectOption("failure");
    await page.locator(".runrow").nth(1).waitFor();
    await page.waitForFunction(()=>document.querySelectorAll(".runrow").length === 7);
    await page.setViewportSize({width:1440,height:840});
    await save("history");
    await page.setViewportSize({width:1440,height:1660});
    await page.getByRole("button",{name:"Settings"}).click();
    await page.getByText("Failure and recovery alerts",{exact:true}).click();
    await page.getByText("Upcoming risks",{exact:true}).click();
    await page.getByText("Save alerts").waitFor();
    await page.getByText("Save risk thresholds").waitFor();
    await page.locator(".publication summary").waitFor();
    await save("settings");
    await page.locator(".publication summary").click();
    await page.getByLabel("Select all in Storefront").check();
    await page.getByRole("textbox",{name:"Public name",exact:true}).first().fill("Product search");
    await save("publication");
    await page.setViewportSize({width:1440,height:1070});
    await page.getByText("Portal maintenance",{exact:true}).click();
    await page.getByLabel("Maintenance portal").selectOption("Storefront");
    await page.getByText(/^Recurring maintenance/).click();
    await page.getByRole("combobox",{name:"Repeat",exact:true}).selectOption("weekly");
    await page.getByLabel("Sunday",{exact:true}).check();
    await page.getByLabel("IANA time zone").fill("Europe/Berlin");
    await page.getByLabel("Local start").fill("03:30");
    await page.getByRole("button",{name:"Preview next five"}).click();
    await page.locator(".occurrences div").nth(4).waitFor();
    await page.getByText("Portal maintenance",{exact:true}).evaluate(node =>
        node.scrollIntoView({block:"start"}));
    await save("maintenance");
    await page.setViewportSize({width:1440,height:900});
    await page.keyboard.press("Escape");
    await page.getByRole("link",{name:"Jobs",exact:true}).click();
    await page.getByText("Checkout",{exact:true}).waitFor();
    await page.getByRole("button",{name:"Manage jobs"}).click();
    await page.getByRole("button",{name:"Select all"}).click();
    await save("management");
    app.sql(`INSERT INTO keepwarm_metrics(event_id,job_id,revision,event_time,due,started,finished,
        outcome,code,duration_ms,reason,recovery,name,description,method,safe_url,timeout_seconds,portal)
        SELECT gen_random_uuid(),id,revision,t,t-interval '1 second',t-interval '80 milliseconds',t,
            CASE WHEN failed THEN 'failure' ELSE 'success' END,CASE WHEN failed THEN 503 ELSE 200 END,
            80,CASE WHEN failed THEN 'http' END,false,name,description,method,url,timeout_seconds,portal
        FROM keepwarm_jobs j CROSS JOIN generate_series(60,1439,10) n
        CROSS JOIN LATERAL (SELECT now()-n*interval '1 minute' AS t,
            (name='Inventory sync' AND n BETWEEN 360 AND 420 OR name='Checkout' AND n IN (740,750)
            OR name='Order tracking' AND n=1140) AS failed) d WHERE enabled ORDER BY t`);
    const {csrf} = await (await page.request.get(app.url+"/api/session")).json();
    const policy = await (await page.request.get(app.url+"/api/settings/dashboard")).json();
    const jobs = policy.jobs.filter(job => job.portal==="Storefront").map(job => ({
        id:job.id,name:job.name==="Catalog search" ? "Product search" : job.name,portal:job.portal
    }));
    const publish = await page.request.put(app.url+"/api/settings/dashboard",{
        headers:{"X-CSRF":csrf},data:{published:true,version:policy.version,jobs}
    });
    assert.equal(publish.status(),200);
    await page.setViewportSize({width:1200,height:640});
    await page.goto(app.url+"/public");
    await page.locator(".hours").first().waitFor();
    await save("public");
} finally {
    await browser.close();
    await app.stop();
}
