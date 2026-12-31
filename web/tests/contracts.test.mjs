import assert from 'node:assert/strict';
import { readFile, readdir } from 'node:fs/promises';
import Ajv from 'ajv';
const root = new URL('../../protocol/', import.meta.url);
const schema = JSON.parse(await readFile(new URL('schema.json', root), 'utf8'));
const ajv = new Ajv({ strict: true });
function withinInt64(value, unsigned) {
  if (!/^(0|-?[1-9][0-9]*)$/.test(value)) return false;
  const number = BigInt(value);
  return number >= (unsigned ? 0n : -9223372036854775808n) && number <= 9223372036854775807n;
}
ajv.addFormat('int64', value => withinInt64(value, false));
ajv.addFormat('uint63', value => withinInt64(value, true));
const validate = ajv.compile(schema);
for (const name of await readdir(new URL('fixtures/', root))) {
  if (!name.endsWith('.json')) continue;
  Deno.test(`shared contract: ${name}`, async () => {
    const fixture = JSON.parse(await readFile(new URL(`fixtures/${name}`, root), 'utf8'));
    assert.ok(validate(fixture), JSON.stringify(validate.errors));
    if (name === 'snapshot-numeric-boundary.json') {
      assert.equal(BigInt(fixture.revision), 9007199254740993n);
      assert.equal(BigInt(fixture.cash), -9223372036854775808n);
    }
  });
}
const snapshot = JSON.parse(await readFile(new URL('fixtures/snapshot.json', root), 'utf8'));
for (const [field, value] of [['revision', 9007199254740992], ['cash', '9223372036854775808'], ['tick', '-1'], ['revision', '01']]) {
  Deno.test(`reject invalid numeric encoding ${field}=${value}`, () => assert.equal(validate({ ...snapshot, [field]: value }), false));
}
Deno.test('reject an unsupported command kind', () => {
  assert.equal(validate({ type: 'command', requestId: 'bad', expectedWorldEpoch: '1', payload: { kind: 'arbitrary' } }), false);
});
Deno.test('station construction uses exact definition identities and canonical decimal fences', async () => {
  const fixture=JSON.parse(await readFile(new URL('fixtures/command-station-building.json',root),'utf8'));
  assert.ok(validate(fixture),JSON.stringify(validate.errors));
  for(const [field,value] of [['expectedMinute',517],['stationId','01'],['expectedStationRevision','-1']]) {
    const invalid=structuredClone(fixture);invalid.payload.query[field]=value;
    assert.equal(validate(invalid),false,field);
  }
  const invalid=structuredClone(fixture);invalid.payload.query.definition.extra='unexpected';assert.equal(validate(invalid),false);
});
Deno.test('subsidiary trades carry an economy query, buy or sell and a canonical price', async () => {
  const fixture=JSON.parse(await readFile(new URL('fixtures/command-subsidiary.json',root),'utf8'));
  assert.ok(validate(fixture),JSON.stringify(validate.errors));
  for(const [field,value] of [['action','lease'],['expectedPrice',12248730],['expectedPrice','012248730'],['query',null]]) {
    const invalid=structuredClone(fixture);invalid.payload[field]=value;
    assert.equal(validate(invalid),false,field);
  }
  const sell=structuredClone(fixture);sell.payload.action='sell';assert.ok(validate(sell));
  const extra=structuredClone(fixture);extra.payload.half=true;assert.equal(validate(extra),false);
});
Deno.test('bank commands carry the bank quote, an offered term and canonical positive amounts', async () => {
  const load=async name=>JSON.parse(await readFile(new URL(`fixtures/command-bank-${name}.json`,root),'utf8'));
  const [borrow,deposit,repay,cancel]=await Promise.all(['borrow','deposit','repay','cancel'].map(load));
  for(const fixture of [borrow,deposit,repay,cancel]) assert.ok(validate(fixture),JSON.stringify(validate.errors));
  for(const fixture of [borrow,deposit]) for(const [field,value] of [['years',2],['years','1'],['amount','0'],['amount','-5'],['amount',5]]) {
    const invalid=structuredClone(fixture);invalid.payload[field]=value;assert.equal(validate(invalid),false,field);
  }
  for(const [field,value] of [['loans',[]],['loans',['1','1']],['loans',['0']],['amount','0']]) {
    const invalid=structuredClone(repay);invalid.payload[field]=value;assert.equal(validate(invalid),false,field);
  }
  for(const [field,value] of [['mode','later'],['expectedAmount','-1'],['deposits',[]]]) {
    const invalid=structuredClone(cancel);invalid.payload[field]=value;assert.equal(validate(invalid),false,field);
  }
  const later=structuredClone(cancel);later.payload.mode='atMaturity';later.payload.expectedAmount='0';assert.ok(validate(later));
  const subject=structuredClone(borrow);subject.payload.query.subject='bond';assert.equal(validate(subject),false);
  const extra=structuredClone(borrow);extra.payload.loans=['1'];assert.equal(validate(extra),false);
});
Deno.test('stock trades carry a company quote, buy or sell, positive units and a canonical price', async () => {
  const fixture=JSON.parse(await readFile(new URL('fixtures/command-stock-trade.json',root),'utf8'));
  assert.ok(validate(fixture),JSON.stringify(validate.errors));
  for(const [field,value] of [['action','short'],['amount',0],['amount','10'],['amount',1.5],['amount',2147483648],
    ['expectedPrice',10000],['expectedPrice','010000'],['query',null]]) {
    const invalid=structuredClone(fixture);invalid.payload[field]=value;
    assert.equal(validate(invalid),false,field);
  }
  const sell=structuredClone(fixture);sell.payload.action='sell';assert.ok(validate(sell));
  const negative=structuredClone(fixture);negative.payload.expectedPrice='-5';assert.ok(validate(negative));
  const extra=structuredClone(fixture);extra.payload.status='open';assert.equal(validate(extra),false);
  const missing=structuredClone(fixture);delete missing.payload.amount;assert.equal(validate(missing),false);
});
Deno.test('stadium renames carry the owner, both drafted names and the confirmed names they replace', async () => {
  const fixture=JSON.parse(await readFile(new URL('fixtures/command-stadium-rename.json',root),'utf8'));
  assert.ok(validate(fixture),JSON.stringify(validate.errors));
  for(const [field,value] of [['ownerId','0'],['ownerId',5],['ownerId','05'],['stadiumName',null],['teamName',7],
    ['stadiumName','x'.repeat(1025)],['expectedStadiumName','x'.repeat(257)],['expectedTeamName',0]]) {
    const invalid=structuredClone(fixture);invalid.payload[field]=value;
    assert.equal(validate(invalid),false,field);
  }
  const named=structuredClone(fixture);named.payload.expectedStadiumName='Old';named.payload.expectedTeamName='';named.payload.teamName='';
  assert.ok(validate(named));
  for(const field of ['expectedStadiumName','expectedTeamName','stadiumName','teamName']){
    const missing=structuredClone(fixture);delete missing.payload[field];assert.equal(validate(missing),false,field);
  }
  const extra=structuredClone(fixture);extra.payload.expectedRevision='1';assert.equal(validate(extra),false);
});
Deno.test('the default bell command carries the bell shown and the bell chosen', async () => {
  const fixture=JSON.parse(await readFile(new URL('fixtures/command-default-bell.json',root),'utf8'));
  assert.ok(validate(fixture),JSON.stringify(validate.errors));
  for(const [field,value] of [['bell',null],['bell','{87B1BA1B-C18F-4E39-AD50-245255F34388}'],['expected',null],['expected',{}]]) {
    const invalid=structuredClone(fixture);invalid.payload[field]=value;
    assert.equal(validate(invalid),false,field);
  }
  const extra=structuredClone(fixture);extra.payload.volume=1;assert.equal(validate(extra),false);
});
Deno.test('the world information command carries the texts shown and the texts entered', async () => {
  const fixture=JSON.parse(await readFile(new URL('fixtures/command-world-info.json',root),'utf8'));
  assert.ok(validate(fixture),JSON.stringify(validate.errors));
  for(const [field,value] of [['info',null],['info',{}],['info',{name:'x'.repeat(129)}],['info',{name:'',author:null}],['info',{name:'',description:'x'.repeat(2001)}],['expected',{name:'',title:''}]]) {
    const invalid=structuredClone(fixture);invalid.payload[field]=value;
    assert.equal(validate(invalid),false,field);
  }
});
Deno.test('bankruptcy settings carry canonical positive increments only', async () => {
  const fixture=JSON.parse(await readFile(new URL('fixtures/command-bankruptcy.json',root),'utf8'));
  assert.ok(validate(fixture),JSON.stringify(validate.errors));
  for(const [field,value] of [['increment','0'],['increment',100000000000],['expectedIncrement','010000000000'],['increment','-1']]) {
    const invalid=structuredClone(fixture);invalid.payload[field]=value;
    assert.equal(validate(invalid),false,field);
  }
  const extra=structuredClone(fixture);extra.payload.showMessage=true;assert.equal(validate(extra),false);
  for(const [value,valid] of [[true,true],[false,true],['true',false]]) {
    const hard=structuredClone(fixture);hard.payload.hardBankruptcy=value;assert.equal(validate(hard),valid,String(value));
  }
});
