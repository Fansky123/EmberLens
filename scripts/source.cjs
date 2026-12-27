// Build a local review archive from source paths only. No publishing step.
const fs = require('node:fs');
const path = require('node:path');
const {execFileSync} = require('node:child_process');
const crypto = require('node:crypto');
const assert = require('node:assert/strict');
const root = fs.realpathSync(path.resolve(__dirname, '..'));
const version = fs.readFileSync(path.join(root, 'Ember/Ember.csproj'), 'utf8').match(/<Version>([\d.]+)<\/Version>/)[1];
const files = new Set(['.gitignore','.gitattributes','LICENSE','README.md','NOTICE.txt','docs/source.md',
  'docs/demo/overview.png','docs/demo/market.png','docs/demo/talents.png','docs/demo/skills.png','docs/demo/roadmap.png','docs/demo/guide.png',
  'installer/EmberLens.nsi','installer/welcome.bmp','Tests/installer.py',
  'scripts/UpdateSigner/UpdateSigner.csproj','scripts/UpdateSigner/Program.cs',
  'scripts/release.cjs','scripts/source.cjs','scripts/installer.cjs','deploy/ember.caddy','deploy/ember.service',
  'server/go.mod','server/go.sum','server/README.md','server/LICENSE.Tavern']);
const include = (dir, pattern) => {
  for(const file of fs.readdirSync(path.join(root, dir))) {
    if(pattern.test(file)) files.add(dir+'/'+file);
  }
};
include('Ember',/^(?:[A-Za-z0-9.]+\.(?:cs|csproj|xaml)|Items\.tsv|Facts\.tsv|Reference\.tsv|TalentNodes\.tsv|mark\.png|rift\.png|ember\.ico)$/);
include('Tests',/^(?:[A-Za-z0-9.]+\.(?:cs|csproj)|replay\.cjs)$/);
include('server/cmd/ember-admin',/^[a-z_]+\.go$/);
include('server/cmd/ember-admin/web',/^(?:admin\.(?:js|css)|index\.html|(?:mark|rift)\.png)$/);
include('server/internal/game',/^[a-z_]+\.go$/);
const list = [...files].sort();
const hash = f => crypto.createHash('sha256').update(fs.readFileSync(f)).digest('hex');
for (const f of list) {
  const resolved=path.resolve(root,f);
  assert(resolved.startsWith(root+path.sep)&&fs.realpathSync(resolved)===resolved&&fs.statSync(resolved).isFile(),f);
  if(!/\.(?:png|ico|bmp)$/.test(f)) {
    const contents=fs.readFileSync(resolved,'utf8');
    assert(!/(?:-----BEGIN [A-Z ]*PRIVATE KEY-----|\bsk-[a-zA-Z0-9_-]{18,}|[A-Za-z]:[\\/]Users[\\/]|[A-Za-z]:[\\/]gocode[\\/]|AKIA[A-Z0-9]{16})/i.test(contents),'Review sensitive material in '+f);
  }
}
const folder=path.join(root,'source');
fs.mkdirSync(folder,{recursive:true});
assert.equal(fs.realpathSync(folder),folder);
const name='EmberLens-'+version+'-source.zip';
const zip=path.join(folder,name);
const run=args=>execFileSync('tar.exe',args,{cwd:root,windowsHide:true});
run(['-a','-cf',zip,...list]);
const entries=run(['-tf',zip]).toString('utf8').trim().split(/\r?\n/).sort();
assert.deepEqual(entries,list);
const work=path.join(root,'work');
fs.mkdirSync(work,{recursive:true});
const test=fs.mkdtempSync(path.join(work,'source-verify-'));
run(['-xf',zip,'-C',test]);
for (const f of list) assert.equal(hash(path.join(test,f)),hash(path.join(root,f)),f);
fs.writeFileSync(path.join(folder,'SHA256SUMS.txt'),hash(zip)+'  '+name+'\n');
console.log('Verified',list.length,'files in',zip,'extracted to',test);
