const fs=require('fs'),d='.claude/plans/s152/records/';const all=JSON.parse(fs.readFileSync(d+'edits.json','utf8'));
const e=all.find(x=>x.new.includes('and "Prøv igen", and no hours beside it.'));
if(!e)throw 'sentence not found';
const nl=e.new.includes('\r\n')?'\r\n':'\n';
e.new=e.new.replace('and "Prøv igen", and no hours beside it.',()=>'and "Prøv igen". The leader\'s panel then shows no hours beside it. The employee\'s own page keeps its grid,'+nl+'  which holds their own typing; a side card that could not be read says so.');
fs.writeFileSync(d+'edits-now.json',JSON.stringify(all.filter(x=>x.file!=='ROADMAP.md'),null,1));
fs.writeFileSync(d+'edits-at-close.json',JSON.stringify(all.filter(x=>x.file==='ROADMAP.md'),null,1));
