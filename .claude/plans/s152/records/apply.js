// usage: node apply.js <edits file>; run from the repo root. Applies all or nothing.
const fs=require('fs');const list=JSON.parse(fs.readFileSync(process.argv[2],'utf8'));const files={};let bad=0;
for(const e of list){const raw=files[e.file]??fs.readFileSync(e.file,'utf8');const crlf=raw.includes('\r\n');
 const conv=s=>{s=s.replace(/\r\n/g,'\n');return crlf?s.replace(/\n/g,'\r\n'):s};const o=conv(e.old),n=raw.split(o).length-1;
 if(n!==1){console.log('BAD',n,e.file,e.why);bad++;continue}
 files[e.file]=raw.replace(o,()=>conv(e.new));}
if(bad)process.exit(1);for(const f in files)fs.writeFileSync(f,files[f]);console.log('applied',list.length,'edits in',Object.keys(files).length,'files');
