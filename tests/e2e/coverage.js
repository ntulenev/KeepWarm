import { provision } from "./server.js";

const cluster = await provision({storageTests:true});
try {
    cluster.runTests(["test","src/KeepWarm.Tests/KeepWarm.Tests.csproj","-c","Release","--no-build",
        "--collect","Code Coverage;Format=cobertura","--results-directory","artifacts/coverage/full"]);
} finally {
    await cluster.stop();
}
