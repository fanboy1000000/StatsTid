const fs=require('fs');const Q='docs/operations/quality-finding-register.md',S='.claude/skills/launch-demo-system/SKILL.md',L='docs/sprints/SPRINT-152.md',F='docs/FRONTEND.md';
const E=[
[Q,'and the month cannot be sent while a stored value is unknown. Was:','and the month page, the only screen an employee sends from, does not send while it holds a cell whose stored value it does not know (limit: QUAL-338). Was:'],
[Q,'instead of the API\'s error field — raw JSON on screen, or "HTTP 403" when the body is empty.','instead of the API\'s error field — raw JSON on screen, or "HTTP 403" when the body is empty. *(S152, TASK-15270: the month page now shows the server\'s sentence for `work_time_interval_unreadable` and `skema_cell_hours_over_24`; the general case stands.)*'],
[Q,'not the real one. | Stale balances; month sent after a refused save |','not the real one. **Added 2026-12-23 (S152 Step 7a):** a refused save puts back every cell in the batch, also those that were right; the message names at most five days, not the cells. | Stale balances; month sent after a refused save |'],
];
const T={};let bad=0;for(const [f,o,n] of E){let s=T[f]??fs.readFileSync(f,'utf8');const k=s.split(o).length-1;if(k!==1){console.log('BAD',k,f,o.slice(0,60));bad++;continue}T[f]=s.replace(o,()=>n)}
if(bad)process.exit(1);for(const f in T)fs.writeFileSync(f,T[f]);console.log('ok',E.length);
