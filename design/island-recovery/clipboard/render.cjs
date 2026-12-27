const render=(k)=>{
const w=560,h=272,P=new Uint8Array(w*h),out=[],write=(...a)=>{for(const b of a)out.push(b&255)},u=x=>write(x,x>>8),str=s=>write(...Array.from(s,c=>c.charCodeAt(0)))
str("GIF89a");u(w);u(h);write(0xf4,0,0)
const pal=['000000','ffffff','acb2bf','93d3ff','61edb7','24252b','162937','ffb969','ffabb5','dbb8ff','39435c','152139','b9bde8','ecd1eb','b7a6d5','8f86bb','706ba2','55568e','393f71','2a3059','192040','121731','17191e','394049','243445','122f28','6e8dda','8660ed','58cbdb','3b477c','f3f4fa','a0a2b6']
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
function frame(delay){
write(33,249,4,4);u(delay);write(0,0,44);u(0);u(0);u(w);u(h);write(0,5)
let bytes=[],bits=0,n=0,dict=new Map(),next=34,size=6
function code(v){bits|=v<<n;n+=size;while(n>=8){bytes.push(bits&255);bits>>>=8;n-=8}}
code(32);let a=P[0];for(let i=1;i<P.length;i++){let b=P[i],key=a*32+b,hit=dict.get(key);if(hit!==undefined){a=hit;continue}code(a);if(next===1<<size)size++;dict.set(key,next++);if(next===4000){code(32);dict.clear();size=6;next=34}a=b}
code(a);if(next===1<<size)size++;code(33);if(n)bytes.push(bits);for(let i=0;i<bytes.length;i+=255){let q=bytes.slice(i,i+255);write(q.length,...q)}write(0)}
function smooth(t){t=Math.max(0,Math.min(1,t));return t*t*(3-2*t)}
let frames=[0,.06,.12,.18,.24,.3,.36,1,1.1,1.2,1.3,1.4,1.5,1.6,1.7,1.8,1.9,2,2.1,2.2,2.3,2.4,2.5,2.6,2.7,2.8,2.9,3,3.06,3.12,3.18,3.24,3.3,4,4.06,4.12,4.18,4.24,4.3];for(let t of frames.slice(15).concat(frames.slice(0,15))){
P.set(bg);let o=smooth(t/.3),p=smooth((t-1.35)/.36),d=smooth((t-3)/.3),e=smooth((t-4)/.3),W=[344,466,398,370][k],H=[202,202,216,190][k],X=280-W/2,Y=24
let width=212+o*(W-212)-d*(W-270)-58*e,height=50+o*(H-50)-d*(H-54)-4*e
box(280-width/2,Y+5,width,height,24,16);box(280-width/2,Y,width,height,24,0)
const R=(x,y,a,b,r,c)=>box(X+x,Y+y,a,b,r,c),T=(s,x,y,c,z)=>txt(s,X+x,Y+y,c,z)
function pic(i,x,y){if(i===0)land(X+x,Y+y,32,26);else{R(x,y,32,26,7,i===1?6:25);T(i===1?'T':'/',x+10,y+6,i===1?3:4,2)}}
function note(x,y){T('DESIGN REVIEW AT 3 PM.',x,y);T('BRING THE LATEST MOCKUPS',x,y+15,2);T('AND MOTION STUDIES.',x,y+30,2)}
let cx,cy
function copy(x,y){cx=x+36;cy=y+13;R(x,y,72,26,13,t>2.93?4:30);T('COPY',x+24,y+10,0)}
if(t<.3||t>4.24){box(186,33,32,32,7,27);dot(202,49,12,28);dot(207,52,10,11);txt('ORBIT',229,39);txt('MIRA',229,53,2);for(let i=0;i<7;i++){let a=3+Math.abs(Math.sin(t*9+i))*12;box(342+i*4,49-a/2,2,a,1,3)}}
else if(t<3.24){
clip=[Math.ceil(284-width/2),Y+4,Math.floor(276+width/2),Math.floor(Y+height-5)]
if(k!==3){T('ABCD'[k],21,18,3,2);T('CLIPBOARD',46,18,1,2);T('03',W-43,22,3)}
const names=['MOUNTAIN VIEW','DESIGN REVIEW','SUTRA.APP/DOCS']
function row(i,y,len){let sel=i===(p>.45?1:0);R(12,y,len,43,11,sel?6:0);pic(i,22,y+9);T(names[i],66,y+11);T(['IMAGE','TEXT','LINK'][i],66,y+26,sel?3:2)}
if(k===0){for(let i=0;i<3;i++)row(i,49+i*47,W-24);copy(W-96,57+47*p)}
if(k===1){for(let i=0;i<3;i++)row(i,49+i*47,177);R(202,48,1,134,0,5);T('PREVIEW',221,55,3);if(p<.45)land(X+221,Y+73,218,109);else{note(221,85);copy(369,155)}}
if(k===2){clip=[X+8,69,X+W-8,175];for(let i=0;i<3;i++){let l=Math.round(75+(i-p)*260);R(l,51,248,95,14,22);if(!i)land(X+l,Y+51,248,95);else{T(names[i],l+19,67,3);if(i===1)note(l+19,88)}}clip=[0,0,w,h];T((p>.45?'2':'1')+' / 3',W/2-15,178,2);copy(W-98,168);T('NEXT',25,178,3)}
if(k===3){R(15,14,W-30,36,18,5);T(t<1?'SEARCH CLIPBOARD':'DESIGN'.slice(0,Math.min(6,1+Math.floor((t-1)*8))),33,28,t<1?2:1);T('D',W-42,27,3,2);if(p<.45){row(0,56,W-24);row(1,104,W-24);T('3 RECENT CLIPS',25,164,2)}else{row(1,59,W-24);note(32,119);copy(W-100,134)}}
clip=[0,0,w,h]
if(t>1&&t<3.06){let a=smooth((t-1)/.4),q=smooth((t-2.24)/.64),mx=X+(1-q)*((1-a)*W+a*(k===2?42:126))+q*(cx+6),my=Y+(1-q)*((1-a)*H+a*(k===2?177:114))+q*cy;for(let j=0;j<14;j++){box(mx-1,my+j-1,Math.floor(j*.68)+3,3,0,0);box(mx,my+j,Math.floor(j*.68)+1,1,0,1)}}
}else if(t<=4.12){dot(177,51,14,25);txt('+',172,44,4,2);txt('COPIED',203,44,4,2);txt('PASTE WITH CTRL + V',285,48,1)}
frame(t===0?48:t===.36?50:t===1.8?62:t===3.3?120:6)
}
write(59);let b64='',A='ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789+/'
for(let i=0;i<out.length;i+=3){let z=(out[i]<<16)|(out[i+1]<<8)|out[i+2];b64+=A[z>>18]+A[(z>>12)&63]+(i+1<out.length?A[(z>>6)&63]:'=')+(i+2<out.length?A[z&63]:'=')}
return 'data:image/gif;base64,'+b64
}
for(let i=0;i<4;i++)require("node:fs").writeFileSync(__dirname+"/"+'ABCD'[i]+".gif",Buffer.from(render(i).split(',')[1],"base64"))
