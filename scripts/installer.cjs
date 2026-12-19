// Package the already verified x64 application. Never recompile or replace
// a released portable archive just to add its matching Windows installer.
const assert = require("node:assert/strict");
const crypto = require("node:crypto");
const fs = require("node:fs");
const path = require("node:path");
const {execFileSync} = require("node:child_process");

const root = fs.realpathSync(path.join(__dirname, ".."));
const sha = data => crypto.createHash("sha256").update(data).digest("hex");
const read = file => fs.readFileSync(file);
const opts = {windowsHide:true, timeout:300000, maxBuffer:128*1024*1024};

function buildInstaller(directory) {
    assert(directory, "Specify the work/release-* directory produced by release.cjs");
    const stage = fs.realpathSync(directory);
    const version = read(path.join(root,"Ember/Ember.csproj")).toString()
        .match(/<Version>(\d+\.\d+\.\d+)<\/Version>/)[1];
    const base = "EmberLens-"+version;
    const app = path.join(stage,"app");
    const zip = base+"-win-x64.zip";
    const installer = base+"-Setup-x64.exe";
    const target = path.join(stage,installer);
    const manifest = path.join(stage,"SHA256SUMS.txt");
    const existing = read(manifest).toString("utf8").trimEnd();
    const files = ["EmberLens.exe","LICENSE","NOTICE.txt","README.md"];
    const rows = existing.split(/\r?\n/).map(line=>line.split("  "));
    const sums = Object.fromEntries(rows.map(([sum,name])=>[name,sum]));
    assert.equal(fs.realpathSync(app), app);
    assert.deepEqual(rows.map(r=>r[1]).sort(), [...files,zip].sort(), "Expected an unmodified portable release");
    assert(!fs.existsSync(target), "Refusing to replace an existing installer");
    const archive = path.join(stage,zip);
    assert.equal(sha(read(archive)),sums[zip],"portable ZIP mismatch");
    const tar = args=>execFileSync("tar.exe",args,opts);
    assert.deepEqual(tar(["-tf",archive]).toString().trim().split(/\r?\n/).sort(),[...files].sort());
    for (const file of files) {
        const actual = path.join(app,file);
        assert.equal(fs.realpathSync(actual),actual);
        assert.equal(sha(read(actual)),sums[file],file);
        assert.equal(sha(tar(["-xOf",archive,file])),sums[file],"ZIP mismatch: "+file);
    }
    const nsis = process.env.MAKENSIS || "makensis.exe";
    const out = path.join(fs.mkdtempSync(path.join(stage,"setup-")),installer);
    const args = ["/V2","/WX","/INPUTCHARSET","UTF8","/DVERSION="+version,
        "/DAPPDIR="+app,"/DOUTPUT="+out,path.join(root,"installer/EmberLens.nsi")];
    execFileSync(nsis,args,{...opts,stdio:"inherit"});
    const contents = read(out);
    assert(contents.length>1000000 && contents.subarray(0,2).toString()==="MZ","Invalid installer");
    const sum = sha(contents);
    const text = existing+"\n"+sum+"  "+installer+"\n";
    const pending = path.join(path.dirname(out),"SHA256SUMS.txt");
    fs.writeFileSync(pending,text,{flag:"wx"});
    fs.renameSync(out,target);
    fs.renameSync(pending,manifest);
    fs.rmdirSync(path.dirname(out));
    assert.equal(sha(read(target)),sum);
    console.log("Verified "+target+"\n"+sum+"  "+installer);
}
module.exports=buildInstaller;
if (require.main === module) buildInstaller(process.argv[2]);
