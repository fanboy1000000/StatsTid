// Usage: node save-output.js <agent transcript .jsonl> <output name>. Saves the agent's last assistant text to out/<name>.md.
const fs = require('fs'), path = require('path');
const [src, name] = process.argv.slice(2);
let last = '';
for (const line of fs.readFileSync(src, 'utf8').split('\n')) {
  if (!line.trim()) continue;
  let e; try { e = JSON.parse(line); } catch { continue; }
  if (e.type !== 'assistant' || !e.message || !Array.isArray(e.message.content)) continue;
  const t = e.message.content.filter(c => c.type === 'text').map(c => c.text).join('\n');
  if (t.trim()) last = t;
}
if (!last.includes('slice-summary:')) { console.error('NOT SAVED: no slice-summary in the last message:\n' + last.slice(0, 500)); process.exit(1); }
const out = path.join(__dirname, 'out', name + '.md');
fs.writeFileSync(out, last + '\n');
console.log(out, last.length, 'chars;', (last.match(/^### /gm) || []).length, 'suggestions;', last.split('\n')[0]);
