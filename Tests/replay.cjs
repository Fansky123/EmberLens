const fs=require('node:fs'), path=require('node:path'),{spawnSync}=require('node:child_process'),assert=require('node:assert/strict')
const dir=fs.mkdtempSync(path.join(require('node:os').tmpdir(),'EmberReplay-'))
const exe=path.resolve(process.argv[2]||'dist/EmberLens.exe')
const log=path.join(dir,'UE_game.log'),json=path.join(dir,'report.json')
const base=Date.now()-7200000
let elapsed=0,lines=[],gross=0,cost=0,currency=1750,tickets=100,seconds=0
const emit=(msg)=>{
 const date=new Date(base+elapsed*1000)
 let t=date.toISOString().replaceAll('-','.').replace('T','-').replaceAll(':','.').replace(/\.\d+Z$/,':000')
 lines.push('['+t+'][ 10]TLGame: Display: [Game] '+msg)
}
emit('ItemChange@ Reset PageId=102')
emit('ItemChange@ Add Id=100300 BagNum=1750 in PageId=102 SlotId=4')
emit('ItemChange@ Add Id=888 BagNum=100 in PageId=103 SlotId=1')
emit('----Socket SendMessage STT----XchgSearchPrice----SynId = 6')
lines.push('+refer [888]')
emit('----Socket SendMessage End----')
emit('----Socket RecvMessage STT----XchgSearchPrice----SynId = 6')
lines.push('+currency [100300]','+unitPrices+1 [2]','|   |    |    +2 [3]','|   |    |    +3 [4]')
emit('----Socket RecvMessage End----')
for(let i=0;i<40;i++){
  elapsed+=5
  emit('ItemChange@ ProtoName=Spv3Open start')
  emit('ItemChange@ Update Id=888 BagNum='+(--tickets)+' in PageId=103 SlotId=1')
  emit('ItemChange@ ProtoName=Spv3Open end')
  cost+=3
  emit('SwitchBattleAreaUtil:_JoinFightSuccess()')
  lines.push('+areaId [test_'+i+']','+mapId ['+(100+i%3)+']','+maptype [S4Map]')
  for(let n=0;n<7;n++){
    const dt=5+(i*3+n)%20
    elapsed+=dt;seconds+=dt
    const delta=(i*7+n)%14+1
    currency+=delta;gross+=delta
    emit('ItemChange@ ProtoName=PickItems start')
    emit('ItemChange@ Update Id=100300 BagNum='+currency+' in PageId=102 SlotId=4')
    if(i===17&&n===3)emit('ItemChange@ Add Id=99769 BagNum=12 in PageId=103 SlotId=3')
    emit('ItemChange@ ProtoName=PickItems end')
  }
  emit('SwitchBattleAreaUtil:_JoinFightSuccess()')
  lines.push('+mapId [111000]','+maptype [MainCity]')
}
fs.writeFileSync(log,lines.join('\r\n')+'\r\n')
const c=spawnSync(exe,['--report',log,json],{windowsHide:true,timeout:30000})
assert.equal(c.status,0,c.error?.message)
const o=JSON.parse(fs.readFileSync(json))
assert.equal(o.Maps,40)
assert.equal(o.Seconds,seconds)
assert.equal(o.Net,gross-cost)
assert.equal(o.Quotes,1)
assert.equal(o.Incomplete,0)
assert.deepEqual(o.Missing,[99769])
console.log({gross,cost,...o})
for(let item of [json,log])fs.unlinkSync(item)
fs.rmdirSync(dir)
