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

function num(x,y,str,z,c=1){
 let paths=['5,0 8,1 10,5 10,11 8,15 5,16 2,15 0,11 0,5 2,1 5,0','1,4 6,0 6,16','0,4 2,1 5,0 8,1 10,4 9,7 0,16 10,16','0,2 3,0 7,0 10,3 9,6 6,8 4,8 7,8 10,11 9,14 6,16 3,16 0,14','8,16 8,0 0,11 11,11','10,0 1,0 0,8 4,6 8,6 10,9 10,13 7,16 3,16 0,14','','','5,8 1,6 1,2 4,0 6,0 9,2 9,6 5,8 1,10 0,13 3,16 7,16 10,13 9,10 5,8']
 for(let ch of str){
 if(ch==='.'){dot(x+z,y+7*z,z*1.3,c);x+=6*z;continue}
 let prev;for(let pair of paths[+ch].split(' ')){let [a,b]=pair.split(',').map(Number);if(prev)for(let l=0;l<=32;l++)dot(x+z*(prev[0]+(a-prev[0])*l/32),y+z*(prev[1]-8+(b-prev[1])*l/32),z*1.02,c);prev=[a,b]}x+=15*z
 }return x
}
function swap(x,y){
 for(let j of [-1,1]){box(x-9,y+j*4,19,2,1,3);for(let a=0;a<=5;a++)dot(x+j*(a-9),y+j*(4+a)+1,1,3)}
}
function pill(x,y,W,label,c,fg){box(x-W/2,y-16,W,32,16,c);txt(label,x-3*label.length,y-3,fg)}
for(let i=0;i<114;i++){
 P.set(bg)
 let t=i/20,r=(a,d)=>smooth((t-a)/d),o=r(.55,.32)-r(4.68,.32),L=280-95-([417,335,344,384][k]/2-95)*o,H=52+([98,204,218,174][k]-52)*o,T=28,W=2*(280-L)
 box(L,T+4,W,H,26,16);box(L,T,W,H,26,0)
 let done=t>=3.25,full=t>=1.68,source=full?'12':'1',dest=full?'30.48':'2.54',cx=[435,386,390,406][k],cy=[77,192,123,158][k]
 if(o<.47){swap(217,54);txt('CONVERT',244,48,1,2)}
 else{
 let shell=P.slice()
 function copy(){pill(cx,cy,done?74:68,done?'COPIED':'COPY',done?4:3,0)}
 function input(x,y,z){let end=num(x,y,source,z);if(t<2.28&&Math.floor(t*5)%3)box(end+1,y-9*z,2,18*z,1,3)}
 if(k===0){
 txt('INCHES',104,53,2);input(104,87,1.65);swap(193,78);txt('CENTIMETERS',236,53,3);num(236,87,dest,1.65);copy()
 }
 if(k===1){
 txt('LENGTH',143,55,3);swap(409,57);box(130,82,300,61,16,22);input(150,112,1.85);txt('INCHES',368,109,2);txt('CENTIMETERS',148,158,3);num(148,193,dest,2.22);copy()
 }
 if(k===2){
 input(136,69,1.55);txt('INCHES',201,65,2);txt('LENGTH',383,65,3)
 box(124,98,312,49,13,6);num(138,123,dest,1.24);txt('CM',252,119,3,2);copy()
 num(138,170,full?'304.8':'25.4',1.05);txt('MILLIMETERS',252,167,2)
 box(138,191,284,1,0,5);num(138,213,full?'0.3048':'0.0254',1.05);txt('METERS',252,209,2)
 }
 if(k===3){
 input(118,68,1.55);txt('IN',180,65,2);swap(260,67);num(307,68,dest,1.55);txt('CM',426,65,3)
 let p=1+11*r(1.68,.42)
 for(let j=0;j<=60;j++){let x=120+j*5.32,h=j%5?9:19;box(x,119-h,2,h,1,j<=p*5?3:5)}
 dot(120+5.32*p*5,97,4,3);txt('1 IN / 2.54 CM',121,155,2);copy()
 }
 for(let j=Math.ceil(T+H-10);j<262;j++)P.set(shell.subarray(j*w,(j+1)*w),j*w)
 }
 let a=r(2.35,.85),b=r(3.7,.75),x=Math.round(cx+12+65*(1-a)+75*b),y=Math.round(cy+5+42*(1-a)+35*b)
 if(t>2.35&&t<4.45){
 for(let j=0;j<16;j++)box(x-1,y+j-1,3+Math.floor(.7*j),3,0,0)
 for(let j=0;j<15;j++)box(x,y+j,1+Math.floor(.7*j),1,0,1)
 }
 frame(5)
}
write(59);let b64='',A='ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789+/'
for(let i=0;i<out.length;i+=3){let z=(out[i]<<16)|(out[i+1]<<8)|out[i+2];b64+=A[z>>18]+A[(z>>12)&63]+(i+1<out.length?A[(z>>6)&63]:'=')+(i+2<out.length?A[z&63]:'=')}
return 'data:image/gif;base64,'+b64
}
for(let i=0;i<4;i++)require("node:fs").writeFileSync(__dirname+"/"+'ABCD'[i]+".gif",Buffer.from(render(i).split(',')[1],"base64"))
