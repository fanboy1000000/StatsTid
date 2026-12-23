const fs=require('fs');const Q='docs/operations/quality-finding-register.md';let q=fs.readFileSync(Q,'utf8');
const o='M (needs a broken connection, a server slower than the next save and its read, and no reload before sending; the hours sent are then not those shown)';if(q.split(o).length!==2)throw 'x';
q=q.replace(o,()=>'M (needs a server slower than the next read, and either a broken connection, a reload of the tab while a save is out, or a save from another tab; the hours sent are then not those shown)');fs.writeFileSync(Q,q);console.log('ok');
