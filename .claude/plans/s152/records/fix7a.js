const fs=require('fs');const A='src/Backend/StatsTid.Backend.Api/Endpoints/ApprovalEndpoints.cs',C='src/Backend/StatsTid.Backend.Api/Contracts/ApprovalResponses.cs',L='docs/sprints/SPRINT-152.md',I='docs/sprints/INDEX.md',Q='docs/operations/quality-finding-register.md';
const E=[
[A,'(BYTE-IDENTICAL wire JSON; the shared\n                // pending/by-month element)','(the shared pending/by-month element)',2],
[A,'(the handler-assembled Teamoversigt row; 18 fields\n                // until S146 / TASK-14607 added flexBalanceMonth and flexBalanceState, 21 since S150 /\n                // TASK-15054 added flexOutcome).','(the handler-assembled Teamoversigt row).',1],
[A,'// S116 / TASK-11600 — named record (BYTE-IDENTICAL wire JSON).\n            return Results.Ok(new AllocationBreakdownResponse(','// S116 / TASK-11600 — named record.\n            return Results.Ok(new AllocationBreakdownResponse(',1],
[A,'(BYTE-IDENTICAL wire JSON; the WIDER 15-field\n            // per-employee period row','(the wider per-employee period row',1],
[C,"approval family (ApprovalEndpoints). Each record is an EXACT shape-copy of the anonymous object\n// its handler previously returned: same member NAMES, same ORDER, same nullability — serialized\n// camelCase via the minimal-API JsonSerializerDefaults.Web default, NO [JsonPropertyName].\n// BYTE-IDENTICAL wire JSON.","approval family (ApprovalEndpoints). Serialized camelCase via the minimal-API\n// JsonSerializerDefaults.Web default, no [JsonPropertyName].",1],
[C,'elements are\n/// byte-identical (10 fields), and each op','elements are\n/// the same, and each op',1],
[C,'the WIDER 15-field per-employee\n','the wider per-employee\n',1],
[L,"**OPEN 2026-12-22, on branch `s152-review-fixes`; S151 is not closed yet.**","**OPEN 2026-12-22, on branch `s152-review-fixes`.** Every task is merged; CI-3 and CI-4 are read; Step 7a cycle 1 is ruled (ruling 101) and its fixes are TASK-15270.",1],
[L," CI-1 is read; the eight fixes that wait for nothing are merged, and CI-2 runs on them. The approval work is under way on `s152-approval`. |"," |",1],
[L,"S151's close commit, which does not exist yet. Work starts from `71b3615c`.","S151's close commit, `dbd02ed9`. Work started from `71b3615c`.",1],
[L,"Pending: the first CI run on S152's work.","CI-4 on `bb02e91e` (below); the closing run comes after Step 7a's fixes.",1],
[I,"(in planning, on branch `s152-review-fixes`) | in planning; no code yet |","(on branch `s152-review-fixes`) | in its closing review |",1],
[Q,"Limits (a) and (b) below stand;","Limits (a) and (b) below stand; a third: the reads protect a sent month, so a month still open can be read in the middle of a save, with old and new hours side by side;",1],
];
const T={};let bad=0;for(const [f,o,n,c] of E){let s=T[f]??fs.readFileSync(f,'utf8');const crlf=s.includes('\r\n');const v=x=>crlf?x.replace(/\n/g,'\r\n'):x;const k=s.split(v(o)).length-1;if(k!==c){console.log('BAD',k,f,o.slice(0,70));bad++;continue}T[f]=s.split(v(o)).join(v(n));}
if(bad)process.exit(1);for(const f in T)fs.writeFileSync(f,T[f]);console.log('ok',E.length);
