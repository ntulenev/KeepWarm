import { randomBytes } from "node:crypto";
import { execFileSync, spawn } from "node:child_process";
import { once } from "node:events";
import { readFileSync, existsSync, mkdtempSync, writeFileSync, rmSync, unlinkSync, cpSync } from "node:fs";
import { tmpdir } from "node:os";
import { get } from "node:https";
import { createServer } from "node:net";
import { join, resolve, dirname } from "node:path";
import { setTimeout as delay } from "node:timers/promises";

async function freePort() {
    const socket = createServer().listen(0,"127.0.0.1");
    await once(socket,"listening");
    const port = socket.address().port;
    socket.close();
    return port;
}

export async function provision({legacy=false,storageTests=false,statistics=false,publish="artifacts/publish"}={}) {
    const root = mkdtempSync(join(tmpdir(),"keepwarm-e2e-"));
    const work = join(root,"host");
    const pg = join(root,"pg");
    const passwordFile = join(root,"init");
    const bin = process.env.PGBIN || (process.platform === "win32" ?
        "C:/Program Files/PostgreSQL/15/bin" : "");
    const dbPort = await freePort();
    const port = await freePort();
    const url = "https://localhost:" + port;
    const secret = randomBytes(32).toString("hex");
    const run = (exe,args,cwd=root) => execFileSync(exe,args,
        {cwd, windowsHide:true,encoding:"utf8",stdio:exe.endsWith("pg_ctl") ? "ignore" : ["ignore","pipe","pipe"]});
    let server, postgres;
    async function stopHost() {
        if (server?.exitCode === null && !server.killed) {
            server.kill();
            await once(server,"exit");
        }
    }
    async function stop() {
        await stopHost();
        if (postgres && existsSync(join(pg,"postmaster.pid"))) run(join(bin,"pg_ctl"),["-D",pg,"-m","fast","-w","stop"]);
        if (dirname(root) === resolve(tmpdir()) && root.startsWith(join(tmpdir(),"keepwarm-e2e-")))
            rmSync(root,{recursive:true,force:true,maxRetries:5,retryDelay:200});
    }
    try {
        writeFileSync(passwordFile,secret + "\n",{mode:0o600});
        run(join(bin,"initdb"),["--no-sync","-D",pg,"-A","scram-sha-256","-U","testuser",
            "--pwfile",passwordFile,"-E","UTF8","--locale=C"]);
        unlinkSync(passwordFile);
        run(join(bin,"pg_ctl"),["-D",pg,"-l",join(root,"postgres.log"),"-o",
            "-p " + dbPort + " -h 127.0.0.1" + (statistics ? " -c shared_preload_libraries=pg_stat_statements" : ""),
            "-w","start"]);
        postgres = true;
        if (storageTests) {
            return {stop,runTests:args => execFileSync("dotnet",args,{
                windowsHide:true,stdio:"inherit",
                env:{...process.env,KEEPWARM_TEST_PORT:String(dbPort),KEEPWARM_TEST_SECRET:secret}
            })};
        }
        cpSync(resolve(publish),work,{recursive:true});
        const cli = command => run("dotnet",["KeepWarm.dll",command],work)
            .trim().split(/\r?\n/).map(line => line.split(" = ")[1]);
        const [password,hash] = cli("password");
        const [key,digest] = cli("api-key");
        const [reader,readerHash] = cli("api-key");
        const [runner,runnerHash] = cli("api-key");
        writeFileSync(join(work,"appsettings.json"),JSON.stringify({
            Access:{Admins:{operator:hash,observer:hash},ReadOnlyAdmins:["observer"],Tokens:{robot:digest,reader:readerHash,runner:runnerHash},
                Permissions:{robot:["read","run","manage"],runner:["read","run"]}},
            Database:{ConnectionString:"Host=127.0.0.1;Port=" + dbPort +
                ";Database=postgres;Username=testuser;Password=" + secret}
        }),{mode:0o600});
        async function start() {
            await stopHost();
            server = spawn("dotnet",["KeepWarm.dll","--urls",url],
                {cwd:work, windowsHide:true,stdio:["ignore","ignore","pipe"]});
            let failure = "";
            server.stderr.on("data",b => failure += b);
            // Wait for the published app itself. A bare TCP connection can
            // succeed before the HTTPS host is ready to serve a request.
            const deadline = Date.now() + 90000;
            while (Date.now() < deadline) {
                if (server.exitCode !== null) throw new Error("Host startup failed " +
                    failure.replaceAll(secret,"[redacted]").slice(0,800));
                try {
                    const ready = await new Promise((resolve,reject) => {
                        const probe = get(url + "/health",{
                            family:4,agent:false,rejectUnauthorized:false,timeout:3000
                        },response => {
                            response.resume();
                            response.once("error",reject);
                            response.once("end",() => resolve(response.statusCode === 200));
                        });
                        probe.once("error",reject);
                        probe.once("timeout",() => probe.destroy(new Error("Health check timed out")));
                    });
                    if (ready) return;
                } catch { /* The host may still be starting. */ }
                await delay(100);
            }
            throw new Error("Published host did not start");
        }
        let database = "postgres";
        const sql = command => execFileSync(join(bin,"psql"),["-h","127.0.0.1","-p",
            String(dbPort),"-U","testuser","-d",database,"-X","-A","-t","-v","ON_ERROR_STOP=1",
            "-c",command],{env:{...process.env,PGPASSWORD:secret},encoding:"utf8",windowsHide:true}).trim();
        let originalIds;
        if (legacy) {
            for (const migration of ["001_jobs","002_payload"])
                sql(readFileSync(resolve("src/Persistence/Migrations/"+migration+".sql"),"utf8"));
            sql(`INSERT INTO keepwarm_jobs(id,revision,name,description,url,method,interval_seconds,
                timeout_seconds,enabled) VALUES (gen_random_uuid(),9,'Reports','Daily reports',
                'https://reports.invalid/','GET',86400,10,true),(gen_random_uuid(),4,'Portal',
                'Portal health','https://portal.invalid/','GET',600,5,false)`);
            originalIds = sql("SELECT id FROM keepwarm_jobs ORDER BY id").split(/\s+/);
        }
        async function restore() {
            await stopHost();
            const file = join(root,"backup.dump");
            const script = (name,...args) => execFileSync("pwsh",
                ["-NoProfile","-File",resolve("build",name+".ps1"),"-File",file,...args],{
                    env:{...process.env,PGBIN:bin,PGHOST:"127.0.0.1",PGPORT:String(dbPort),
                        PGUSER:"testuser",PGDATABASE:database,PGPASSWORD:secret},
                    encoding:"utf8",windowsHide:true});
            script("Backup");
            script("Restore","-NewDatabase","restored");
            const settings = join(work,"appsettings.json");
            writeFileSync(settings,readFileSync(settings,"utf8").replace("Database=postgres","Database=restored"));
            database = "restored";
            await start();
        }
        const pauseDatabase = () => run(join(bin,"pg_ctl"),["-D",pg,"-m","fast","-w","stop"]);
        const resumeDatabase = () => run(join(bin,"pg_ctl"),["-D",pg,"-l",join(root,"postgres.log"),"-o", "-p " + dbPort + " -h 127.0.0.1","-w","start"]);
        await start();
        async function rotate() {
            await stopHost();
            const future = new Date(Date.now()+3600000).toISOString();
            const output = run("pwsh",["-NoProfile","-File",resolve("build/Rotate-Token.ps1"),
                "-Settings",join(work,"appsettings.json"),"-Package",work,"-Name","reader","-Expires",future]);
            await start();
            return output.trim().split(/\r?\n/)[0].split(" = ")[1];
        }
        return {url,password,key,reader,runner,start,stop,sql,restore,pauseDatabase,resumeDatabase,rotate,
            stopHost,originalIds,pid:()=>server.pid};
    } catch (error) {
        await stop();
        throw error;
    }
}
