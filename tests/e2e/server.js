import { randomBytes } from "node:crypto";
import { execFileSync, spawn } from "node:child_process";
import { once } from "node:events";
import { existsSync, mkdtempSync, writeFileSync, rmSync, unlinkSync, cpSync } from "node:fs";
import { tmpdir } from "node:os";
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

export async function provision() {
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
        cpSync(resolve("artifacts/publish"),work,{recursive:true});
        writeFileSync(passwordFile,secret + "\n",{mode:0o600});
        run(join(bin,"initdb"),["--no-sync","-D",pg,"-A","scram-sha-256","-U","testuser",
            "--pwfile",passwordFile,"-E","UTF8","--locale=C"]);
        unlinkSync(passwordFile);
        run(join(bin,"pg_ctl"),["-D",pg,"-l",join(root,"postgres.log"),"-o",
            "-p " + dbPort + " -h 127.0.0.1","-w","start"]);
        postgres = true;
        const cli = command => run("dotnet",["KeepWarm.dll",command],work)
            .trim().split(/\r?\n/).map(line => line.split(" = ")[1]);
        const [password,hash] = cli("password");
        const [key,digest] = cli("api-key");
        const [reader,readerHash] = cli("api-key");
        const [runner,runnerHash] = cli("api-key");
        writeFileSync(join(work,"appsettings.json"),JSON.stringify({
            Access:{Admins:{operator:hash},Tokens:{robot:digest,reader:readerHash,runner:runnerHash},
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
            for (let i=0;i<200;i++) {
                if (server.exitCode !== null) throw new Error("Host startup failed " +
                    failure.replaceAll(secret,"[redacted]").slice(0,800));
                try {
                    const socket = new (await import("node:net")).Socket();
                    socket.connect(port,"127.0.0.1");
                    await once(socket,"connect");
                    socket.destroy();
                    return;
                } catch { await delay(100); }
            }
            throw new Error("Published host did not start");
        }
        await start();
        const sql = command => execFileSync(join(bin,"psql"),["-h","127.0.0.1","-p",
            String(dbPort),"-U","testuser","-d","postgres","-X","-A","-t","-v","ON_ERROR_STOP=1",
            "-c",command],{env:{...process.env,PGPASSWORD:secret},encoding:"utf8",windowsHide:true}).trim();
        return {url,password,key,reader,runner,start,stop,sql};
    } catch (error) {
        await stop();
        throw error;
    }
}
