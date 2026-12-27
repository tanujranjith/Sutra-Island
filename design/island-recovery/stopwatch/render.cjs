const render=(k)=>{
const w=560,h=272,P=new Uint8Array(w*h),out=[],write=(...a)=>{for(const b of a)out.push(b&255)},u=x=>write(x,x>>8),str=s=>write(...Array.from(s,c=>c.charCodeAt(0)))
str("GIF89a");u(w);u(h);write(0xf5,0,0)
const pal=['000000','ffffff','acb2bf','93d3ff','61edb7','24252b','162937','ffb969','ffabb5','dbb8ff','39435c','152139','b9bde8','ecd1eb','b7a6d5','8f86bb','706ba2','55568e','393f71','2a3059','192040','121731','17191e','394049','243445','122f28','6e8dda','8660ed','58cbdb','3b477c','f3f4fa','a0a2b6']
for(let j=0;j<32;j++)pal.push((Math.round(255*j/31)).toString(16).padStart(2,'0').repeat(3))
for(let a of pal){let c=parseInt(a,16);write(c>>16,c>>8,c)}
write(33,255,11);str('NETSCAPE2.0');write(3,1,0,0,0)
let clip=[0,0,w,h]
function box(x,y,W,H,r,c){x=Math.round(x);y=Math.round(y);W=Math.round(W);H=Math.round(H);r=Math.min(r,W/2,H/2)
for(let i=Math.max(clip[1],y);i<Math.min(clip[3],y+H);i++){let d=Math.max(0,r-.5-Math.min(i-y,y+H-1-i)),a=Math.round(r-Math.sqrt(r*r-d*d)),l=Math.max(x+a,clip[0]),q=Math.min(x+W-a,clip[2]);if(q>l)P.fill(c,i*w+l,i*w+q)}}
function dot(x,y,r,c){box(x-r,y-r,2*r,2*r,r,c)}
const font='A0e11111f111111 B1e11111e11111e C0f10101010100f D1e11111111111e E1f10101e10101f F1f10101e101010 G0f10101311110f H1111111f111111 I0e04040404040e J0702020212120c K11121418141211 L1010101010101f M111b1515111111 N11191513111111 O0e11111111110e P1e11111e101010 Q0e11111115120d R1e11111e141211 S0f10100e01011e T1f040404040404 U1111111111110e V11111111110a04 W1111111515150a X11110a040a1111 Y11110a04040404 Z1f01020408101f 00e11131519110e 1040c040404040e 20e11010204081f 31e01010e01011e 402060a121f0202 51f10101e01011e 60e10101e11110e 71f010204080808 80e11110e11110e 90e11110f01010e .00000000000606 :00060000000600 /01010204081010 +0004041f040400 -0000001f000000'.split(' ').reduce((a,b)=>(a[b[0]]=b.slice(1),a),{})
function txt(s,x,y,c=1,z=1){for(let ch of s.toUpperCase()){let a=font[ch];if(a)for(let j=0;j<7;j++){let row=parseInt(a.substr(2*j,2),16);for(let i=0;i<5;i++)if(row&(16>>i))box(x+i*z,y+j*z,z,z,0,c)}x+=6*z}}
function land(x,y,W,H){
box(x,y,W,H,0,12);box(x,y+H*.14,W,H*.86,0,13);dot(x+W*.69,y+H*.25,W*.045,1)
for(let l=0;l<8;l++)for(let i=0;i<W;i++){let a=i/W,b=H*(.33+l*.083+.068*Math.sin(a*8+l*2)+.03*Math.sin(a*22+l*7)+.015*Math.sin(a*62+l)+.007*Math.sin(a*123));box(x+i,y+b,1,H-b,0,14+l)}}
land(0,0,w,h);const bg=P.slice()
let prev;function frame(delay){let x=w,y=h,r=0,z=0;for(let j=0;j<w*h;j++)if(!prev||P[j]!=prev[j]){x=Math.min(x,j%w);r=Math.max(r,j%w);y=Math.min(y,j/w|0);z=Math.max(z,j/w|0)}prev=P.slice();if(x>r){x=y=0}let S=[];for(let j=y;j<=z;j++)for(let i=x;i<=r;i++)S.push(P[j*w+i]);
write(33,249,4,4);u(delay);write(0,0,44);u(x);u(y);u(r-x+1);u(z-y+1);write(0,6)
let bytes=[],bits=0,n=0,dict=new Map(),next=66,size=7
function code(v){bits|=v<<n;n+=size;while(n>=8){bytes.push(bits&255);bits>>>=8;n-=8}}
code(64);let a=S[0];for(let i=1;i<S.length;i++){let b=S[i],key=a*64+b,hit=dict.get(key);if(hit!==undefined){a=hit;continue}code(a);if(next===1<<size)size++;dict.set(key,next++);if(next===4000){code(64);dict.clear();size=7;next=66}a=b}
code(a);if(next===1<<size)size++;code(65);if(n)bytes.push(bits);for(let i=0;i<bytes.length;i+=255){let q=bytes.slice(i,i+255);write(q.length,...q)}write(0)}
function smooth(t){t=Math.max(0,Math.min(1,t));return t*t*(3-2*t)}
function arc(x,y,r,p,c,th=2){for(let i=0;i<r*8*p;i++){let v=i*Math.PI/4/r;dot(x+r*Math.sin(v),y-r*Math.cos(v),th/2,c)}}
function clock(x,y,v,scale=1){
let str='00:'+String(Math.floor(v/100)).padStart(2,'0')+'.'+String(v%100).padStart(2,'0'),dx=x-87*scale
for(let ch of str){
 if(ch===':'||ch==='.'){if(ch===':')dot(dx+5*scale,y-7*scale,2.3*scale,1);dot(dx+5*scale,y+(ch===':'?8:16)*scale,2.3*scale,1);dx+=10*scale;continue}
 let seg=['abcdef','bc','abdeg','abcdg','bcfg','acdfg','acdefg','abc','abcdefg','abcdfg'][+ch]
 for(let [i,[sx,sy,u,v]] of [[4,-17,19,-17],[20,-16,20,-1],[20,1,20,16],[4,17,19,17],[3,1,3,16],[3,-16,3,-1],[4,0,19,0]].entries()){
 if(!seg.includes('abcdefg'[i]))continue
 let X=dx+sx*scale,Y=y+sy*scale,U=dx+u*scale,V=y+v*scale
 for(let j=Math.floor(Y-3);j<=V+3;j++)for(let a=Math.floor(X-3);a<=U+3;a++){
 let d=Math.hypot(Math.max(X-a,0,a-U),Math.max(Y-j,0,j-V));if(d<2.15*scale)P[j*w+a]=Math.max(P[j*w+a],32+Math.round(31*Math.min(1,2.15*scale-d)))}
 }dx+=26*scale
}}
function pill(x,y,W,label,c,fg){box(x-W/2,y-16,W,32,16,c);txt(label,x-3*label.length,y-3,fg)}
let frames=Array.from({length:126},(_,i)=>i)
for(let i of frames.slice(61).concat(frames.slice(0,61))){
 P.set(bg);let t=i/20,o=smooth((t-.48)/.28)*(1-smooth((t-5.48)/.3)),lap=t>=2.6,paused=t>=4.45,V=1220+Math.round(Math.min(t,4.45)*100),W=[396,324,338,388][k],H=[88,220,223,194][k],X=280-W/2,Y=24
 let ww=205+(W-205)*o,hh=50+(H-50)*o
 box(280-ww/2,Y+4,ww,hh,25,16);box(280-ww/2,Y,ww,hh,25,0)
 let ax,ay,bx,by
 function controls(A,B,C,D){
 ax=A;ay=B;bx=C;by=D
 pill(A,B,70,paused?'RESET':t>=2.6&&t<2.9?'LAP 2':'LAP',t>2.52&&t<2.83?6:5,1)
 pill(C,D,78,paused?'RESUME':'PAUSE',paused?4:7,0)
 }
 if(o<.4){
 dot(204,49,13,6);arc(204,50,7,1,3,1.6);box(201,39,6,2,1,3);box(203,45,2,6,1,3);clock(275,49,V,.57);for(let j=0;j<5;j++){let l=paused?4:10+7*Math.sin(t*9+j);box(345+j*4,49-l/2,2,l,1,3)}
 }else if(o>.78){
 if(k===0){
 clock(X+111,Y+36,V,.91);txt(paused?'PAUSED':lap?'LAP 02 SAVED':'STOPWATCH',X+34,Y+63,lap?4:3)
 controls(X+256,Y+44,X+338,Y+44)
 }
 if(k===1){
 txt('STOPWATCH',253,Y+22,3);arc(280,Y+96,57,1,5,3);arc(280,Y+96,57,(V%6000)/6000,3,3);
 clock(280,Y+91,V,.56);let s=paused?'PAUSED':lap?'LAP 02':'LAP 01';txt(s,280-s.length*3,Y+113,lap?4:2)
 controls(236,Y+184,324,Y+184)
 }
 if(k===2){
 clock(280,Y+38,V,.96);controls(236,Y+87,324,Y+87);box(X+18,Y+118,W-36,1,0,5)
 txt('LAPS',X+23,Y+133,2);txt('SPLIT',X+144,Y+133,2);txt('TOTAL',X+256,Y+133,2)
 for(let j=0;j<(lap?2:1);j++){let b=lap&&j===0,y=Y+159+j*28,c=b?4:1;txt(b?'LAP 02':'LAP 01',X+23,y,c);txt(b?'00:07.40':'00:07.40',X+131,y,c);txt(b?'00:14.80':'00:07.40',X+245,y,c)}
 }
 if(k===3){
 land(X+21,Y+19,42,42);txt('ORBIT',X+78,Y+25,1,2);txt('MIRA',X+78,Y+47,2)
 for(let j=0;j<8;j++){let l=11+8*Math.sin(j+t*9);box(X+282+j*4,Y+40-l/2,2,l,1,3)}
 box(X+338,Y+33,4,14,2,1);box(X+346,Y+33,4,14,2,1);box(X+20,Y+80,W-40,1,0,5)
 clock(X+106,Y+131,V,.9);txt(paused?'PAUSED':lap?'LAP 02 SAVED':'STOPWATCH',X+30,Y+163,lap?4:3)
 controls(X+245,Y+135,X+329,Y+135)
 }
 let p=smooth((t-3.6)/.69),a=smooth((t-1.77)/.68),e=smooth((t-4.6)/.64)
 let x=Math.round(ax+(bx-ax)*p+70*(1-a)+64*e+11),y=Math.round(ay+(by-ay)*p+60*(1-a)+50*e+6)
 if(t>1.77&&t<5.22){for(let j=0;j<16;j++)box(x-1,y+j-1,3+Math.floor(.7*j),3,0,0);for(let j=0;j<15;j++)box(x,y+j,1+Math.floor(.7*j),1,0,1)}
 }
 frame(i===61?18:5)
}
write(59);let b64='',A='ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789+/'
for(let i=0;i<out.length;i+=3){let z=(out[i]<<16)|(out[i+1]<<8)|out[i+2];b64+=A[z>>18]+A[(z>>12)&63]+(i+1<out.length?A[(z>>6)&63]:'=')+(i+2<out.length?A[z&63]:'=')}
return 'data:image/gif;base64,'+b64
}
for(let i=0;i<4;i++)require("node:fs").writeFileSync(__dirname+"/"+'ABCD'[i]+".gif",Buffer.from(render(i).split(',')[1],"base64"))
