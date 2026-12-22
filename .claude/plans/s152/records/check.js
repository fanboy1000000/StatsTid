// Checks edits.json against the working tree. Changes nothing. Exit 1 on any problem.
// Run: node C:/Users/b200895/source/repos/StatsTid/.claude/plans/s152/records/check.js
const fs = require('fs'), path = require('path');
const root = path.resolve(__dirname, '../../../..');
const edits = JSON.parse(fs.readFileSync(path.join(__dirname, 'edits.json'), 'utf8'));
const forbidden = [/sprints[\\/]INDEX/, /QUALITY\.md/, /model-routing/];
let bad = 0; const spans = {}, texts = {}, table = [];
const count = (t, s) => t.split(s).length - 1;
const pipes = (s) => (s.match(/(?<!\\)\|/g) || []).length;
edits.forEach((e, i) => {
  const problems = [];
  if (!e.file || !e.why || !e.old || !e.new || e.old === e.new) problems.push('field missing or no change');
  if (forbidden.some((r) => r.test(e.file))) problems.push('file must not be touched');
  const p = path.join(root, e.file);
  if (!fs.existsSync(p)) { problems.push('no such file'); }
  else {
    const t = texts[e.file] ??= fs.readFileSync(p, 'utf8');
    const n = count(t, e.old);
    if (n !== 1) problems.push('old occurs ' + n + ' times');
    else {
      const at = t.indexOf(e.old);
      for (const [a, b, j] of spans[e.file] ??= []) if (at < b && a < at + e.old.length) problems.push('overlaps edit ' + j);
      spans[e.file].push([at, at + e.old.length, i + 1]);
      // A table row must keep its number of cells.
      const ls = t.lastIndexOf('\n', at) + 1; let le = t.indexOf('\n', at + e.old.length); if (le < 0) le = t.length;
      const before = t.slice(ls, le), after = t.slice(ls, at) + e.new + t.slice(at + e.old.length, le);
      if (before.startsWith('|')) {
        const want = pipes(before.split('\n')[0]);
        after.split('\n').filter((l) => l.startsWith('|')).forEach((l) => { if (pipes(l) !== want) problems.push('row has ' + pipes(l) + ' pipes, wants ' + want + ': ' + l.slice(0, 30)); });
      }
      if (/\r\n/.test(e.new) && /(?<!\r)\n/.test(e.new)) problems.push('mixed line endings in new');
    }
  }
  if (problems.length) bad++;
  table.push([String(i + 1).padStart(2), problems.length ? 'BAD' : 'ok ', path.basename(e.file).slice(0, 34).padEnd(34), e.why.slice(0, 80), problems.join('; ')].join(' | '));
});
console.log(table.join('\n'));
// New ids must be new, and each must appear as one row after the edits.
let applied = {};
for (const e of edits) { applied[e.file] = (applied[e.file] ?? texts[e.file] ?? '').replace(e.old, () => e.new); }
for (const [file, id] of [...[339, 340, 341, 342, 343, 344, 345].map((n) => ['docs/operations/quality-finding-register.md', '| QUAL-' + n + ' |']), ['docs/operations/hr-follow-up-process-register.md', '| **HRP-031**']]) {
  if (count(texts[file], id) !== 0 || count(applied[file], id) !== 1) { bad++; console.log('BAD new id ' + id); }
}
console.log(`\n${edits.length} edits, ${bad} bad`);
process.exit(bad ? 1 : 0);
