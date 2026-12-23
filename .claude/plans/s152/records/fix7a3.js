const fs=require('fs');const Q='docs/operations/quality-finding-register.md',L='docs/sprints/SPRINT-152.md',F='docs/FRONTEND.md';
let q=fs.readFileSync(Q,'utf8');const o='the message names at most five days, not the cells. |';if(q.split(o).length!==2)throw 'q';
q=q.replace(o,()=>'the message names at most five days, not the cells. After a save that answers late, the absence figures at the top also stay as first loaded (the `shortcut(QUAL-330)` comment in `SkemaPage.tsx`). |');fs.writeFileSync(Q,q);
let f=fs.readFileSync(F,'utf8');const fc=f.includes('\r\n')?'\r\n':'\n';const a='- **Hours are read by `readHours`**';if(f.split(a).length!==2)throw 'f';
f=f.replace(a,()=>'- **A month page that opens waits for the saves an earlier page left** (`src/lib/pageSaves.ts`), at most 15 seconds. The cells'+fc+'  of a save still unanswered then are unknown until they are read after its answer.'+fc+a);fs.writeFileSync(F,f);
let l=fs.readFileSync(L,'utf8');const lc=l.includes('\r\n')?'\r\n':'\n';l=l.replace(/\s*$/,'')+lc+[
'',
'**Cycle 2 at `dfeee0b5`** (TASK-15270, `ux`, Sonnet). Both lenses APPROVED-WITH-WARNINGS (2 + 2); cycle 1\'s points closed, both refutations hold. Ruling 102, all fixed in `2ac42a8e`:',
'',
'- **WARNING (Fable; older than S152):** a month page opened again showed old hours as settled while an earlier page\'s slow save was still out, so other hours than those shown could be sent.',
'- **WARNING (Codex):** after a lost answer the quota dialog dropped later typing and blamed another person.',
'- **WARNING (Codex):** "Kvoterne er hentet igen" was said before the read had finished.',
'- **WARNING (Fable):** an unregistered shortcut tag. Gone; the round\'s one new tag is registered under QUAL-330.',
'- **NOTE `(unproven)`, closed (Codex):** the month link opens the right person\'s month. The address holds no person, and the page shows the logged-in one (Fable, read in the code).',
'- **Evidence:** vitest 2269 in 166 files; 29 mutations caught.',
].join(lc)+lc;fs.writeFileSync(L,l);console.log('ok');
