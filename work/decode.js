const A = "06 00 00 00 68 31 4a 20 01 00 56 70 63 7a 01 11 ff 70 33 66 73 01 02 00 00 00 00 70 51 75 42 01 02 00 00 00 00 76 51 75 42 01 00 74 64 63 61 01 00";
const B = "06 00 00 00 68 31 4a 20 01 00 56 70 63 7a 01 11 ff 70 33 66 73 01 02 01 00 00 00 70 51 75 42 01 02 00 00 00 00 76 51 75 42 01 00 74 64 63 61 01 00";
const MINE = "06 00 00 00 68 31 4a 20 01 00 56 70 63 7a 01 11 ff 70 23 66 73 01 11 01 70 51 72 42 01 11 00 76 51 72 42 01 00 74 74 63 61 01 00";
function parse(hex){
  const b = hex.trim().split(/\s+/).map(x=>parseInt(x,16));
  let i=0; const u32=()=>{const v=(b[i]|(b[i+1]<<8)|(b[i+2]<<16)|(b[i+3]<<24))>>>0;i+=4;return v;};
  const count=u32(); const out=[];
  while(i<b.length && out.length<count){
    const key=u32(); const flags=b[i++]; const type=b[i++];
    let val;
    if(type===0x00) val=null;
    else if(type===0x11){ val=b[i++]; if(val>127) val-=256; }
    else if(type===0x02){ val=(b[i]|(b[i+1]<<8)|(b[i+2]<<16)|(b[i+3]<<24)); i+=4; }
    else if(type===0x1a){ const n=u32(); val=String.fromCharCode(...b.slice(i,i+n)); i+=n; }
    else { val="<type "+type+" desconocido>"; break; }
    out.push({key, flags, type:type.toString(16).padStart(2,'0'), val});
  }
  return {count, out, rest:b.length-i};
}
for (const [name,hex] of [["REAL-A",A],["REAL-B",B],["MIO-B",MINE]]){
  const r=parse(hex);
  console.log(`== ${name} count=${r.count} leftover=${r.rest}`);
  r.out.forEach(e=>console.log(`   key=${e.key} (0x${e.key.toString(16)}) flags=${e.flags} type=0x${e.type} value=${JSON.stringify(e.val)}`));
}
