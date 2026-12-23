const fs=require('fs');const Q='docs/operations/quality-finding-register.md',O='.claude/plans/s152/OWNER-RUN.md';
const row=fs.readFileSync(Q,'utf8').split(/\r?\n/).find(l=>l.startsWith('| QUAL-338 '));console.log(row);
let o=fs.readFileSync(O,'utf8');const E=[
['| 3 | Dorte | Send the month. Then look at "Mine perioder" | No button that sends from the list; a month to correct has "Åbn måneden" |','| 3 | Dorte, then Marianne, then Dorte | Dorte sends the month. Marianne rejects it. Dorte opens "Mine perioder" | The rejected month has "Åbn måneden", which opens it on the month page. No button sends it from the list |'],
['The second refuses, says that the month has changed, and shows the new status |','The second refuses with "måneden er ændret eller behandlet i mellemtiden", and shows the new status |']];
for(const [a,b] of E){if(o.split(a).length!==2)throw a.slice(0,30);o=o.replace(a,()=>b)}fs.writeFileSync(O,o);console.log('ok');
