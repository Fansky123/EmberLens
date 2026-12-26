// Windows x64 build. Keep all credentials and live application data out of artifacts.
const fs = require("node:fs");
const path = require("node:path");
const crypto = require("node:crypto");
const { spawnSync } = require("node:child_process");
const assert = require("node:assert/strict");

const root = path.resolve(__dirname, "..");
const options=process.argv.slice(2);
const sign=options.includes("--sign-updates");
const notes=process.env.EMBER_UPDATE_NOTES?.trim();
if(sign)assert(!options.includes("--portable-only")&&notes,"Signing requires both packages and EMBER_UPDATE_NOTES");
const dotnet = process.env.DOTNET_EXE || options.find(x=>!x.startsWith("--")) || "dotnet";
const version = fs.readFileSync(path.join(root,"Ember/Ember.csproj"), "utf8").match(/<Version>([\d.]+)<\/Version>/)[1];
fs.mkdirSync(path.join(root,"work"),{recursive:true});
const stamp = fs.mkdtempSync(path.join(root,"work","release-"+version+"-"));
const app = path.join(stamp,"app");
const tests = path.join(root,"Tests","bin","Release","net10.0-windows","win-x64");
const archive = path.join(stamp,"EmberLens-"+version+"-win-x64.zip");
const sha = buf => crypto.createHash("sha256").update(buf).digest("hex");
const hash = file => sha(fs.readFileSync(file));

function call(bin,args,{cwd=root,env={},silent=false}={}) {
    const result=spawnSync(bin,args,{cwd,env:{...process.env,...env},windowsHide:true,
        maxBuffer:150*1024*1024, timeout:240000});
    if(!silent && result.stdout) process.stdout.write(result.stdout);
    if(result.stderr) process.stderr.write(result.stderr);
    if(result.error) throw result.error;
    assert.equal(result.status,0,bin+" failed");
    return result.stdout;
}
function copy(src,dst){fs.mkdirSync(path.dirname(dst),{recursive:true});fs.copyFileSync(src,dst)}
console.log("Staging "+stamp);
fs.mkdirSync(app,{recursive:true});
call("go",["-C","server","vet","./..."]);
call(dotnet,["build","Tests/Tests.csproj","-c","Release","--nologo"]);
const client = path.join(tests,"Tests.exe");
call(client,[]);
call("go",["-C","server","test","./...","-count=1","-v"],{env:{EMBER_TEST_CLIENT:client}});
// Optional integration against the shared account server. Its Ember endpoint
// validates a stricter set of top-level fields than the standalone service.
if(process.env.EMBER_SHARED_SERVER){
    call("go",["-C",path.resolve(process.env.EMBER_SHARED_SERVER),"test","./cmd/tavern-admin","-run","Ember|SharedWallet","-count=1","-v"],{env:{EMBER_TEST_CLIENT:client}});
}
call(dotnet,["publish","Ember/Ember.csproj","-c","Release","-o",app,"--no-restore"]);
const exe=path.join(app,"EmberLens.exe");
const replay=call(process.execPath,["Tests/replay.cjs",exe],{silent:true}).toString();
console.log("Replay  "+replay.split("Runs:")[0].trim().replace(/\s+/g," "));
call(exe,["--preview",path.join(stamp,"demo")]);
for(let page=0;page<=9;page++)for(const variant of ["page-","small-"])
    assert(fs.statSync(path.join(stamp,"demo",variant+page+".png")).size>5000);

for(const screen of ["growth","growth-small","talent-pick","roadmap","roadmap-small","daily","daily-small","overlay","folded","editable","ring","quick"])
    assert(fs.statSync(path.join(stamp,"demo",screen+".png")).size>1500);
const docs=["LICENSE","NOTICE.txt","README.md"];
for(const src of docs)copy(path.join(root,src),path.join(app,src));
const files=["EmberLens.exe",...docs];
call("tar.exe",["-a","-cf",archive,...files],{cwd:app});
for(const item of files)assert.equal(sha(call("tar.exe",["-xOf",archive,item],{silent:true})),hash(path.join(app,item)),item);
const sums=Object.fromEntries(files.map(it=>[it,hash(path.join(app,it))]));
sums[path.basename(archive)]=hash(archive);
fs.writeFileSync(path.join(stamp,"SHA256SUMS.txt"),Object.entries(sums).map(([name,checksum])=>checksum+"  "+name).join("\n")+"\n");
console.log("Verified "+archive);
if(!options.includes("--portable-only"))require("./installer.cjs")(stamp);
if(sign){
    call(dotnet,["run","--project","scripts/UpdateSigner","-c","Release","--","sign",stamp,version,notes]);
    call(client,["--verify-update",stamp]);
}
