const fs=require('fs');
const F=process.argv[2]||"tactics/kase.fmf";
const b=fs.readFileSync(F);
console.log("len",b.length);
console.log("hex",b.subarray(0,48).toString('hex'));
// palabras de 4 y 8 bytes
const w4=new Set(),w8=new Set();
for(let i=0;i+4<=b.length;i+=4) w4.add(b.readUInt32LE(i));
for(let i=0;i+8<=b.length;i+=8) w8.add(b.readBigUInt64LE(i));
console.log("u32 distintas",w4.size,"u64 distintas",w8.size);
function fnv1a64(s){let h=0xcbf29ce484222325n;for(const c of Buffer.from(s,'utf8')){h^=BigInt(c);h=BigInt.asUintN(64,h*0x100000001b3n);}return h;}
function fnv164(s){let h=0xcbf29ce484222325n;for(const c of Buffer.from(s,'utf8')){h=BigInt.asUintN(64,h*0x100000001b3n);h^=BigInt(c);}return h;}
function fnv1a32(s){let h=0x811c9dc5;for(const c of Buffer.from(s,'utf8')){h^=c;h=Math.imul(h,0x01000193)>>>0;}return h>>>0;}
function crc32(s){let c,crc=0xFFFFFFFF;const buf=Buffer.from(s,'utf8');for(let n=0;n<buf.length;n++){c=(crc^buf[n])&0xFF;for(let k=0;k<8;k++)c=c&1?0xEDB88320^(c>>>1):c>>>1;crc=(crc>>>8)^c;}return (crc^0xFFFFFFFF)>>>0;}
const names=["gk","sk","bsk","cb","bcb","bpd","fb","wb","awb","cwb","dm","dlp","anchor","half_back","hb","cm","bwm","b2b","mezzala","mez","ap","am","eng","if","iw","w","winger","wm","wfd","wf","af","cf","pf","tm","poacher","p","ss","trequartista","t","ncbb","libero","l","ra","sv","vol","car","carrilero","defensive_midfielder","centre_back","full_back","wing_back","central_midfielder","inside_forward","advanced_forward","complete_forward","pressing_forward","winger","wide_forward","ball_playing_centre_back","sweeper_keeper","deep_lying_playmaker","advanced_playmaker","mezzala","box_to_box","target_forward","poacher","trequartista","carrilero","segundo_volante","regista","anchor","half_back","pressing_forward"];
let hits=0;
for(const n of names){
  const cands={fnv1a64:fnv1a64(n),fnv164:fnv164(n)};
  for(const [k,v] of Object.entries(cands)){ if(w8.has(v)){console.log("HIT64",n,k,v.toString(16));hits++;} }
  const c32={fnv1a32:fnv1a32(n),crc32:crc32(n)};
  for(const [k,v] of Object.entries(c32)){ if(w4.has(v)){console.log("HIT32",n,k,v.toString(16));hits++;} }
}
console.log("hits",hits);
