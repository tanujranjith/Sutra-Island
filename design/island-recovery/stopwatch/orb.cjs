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

for(let i=0;i<145;i++){
 P.set(bg)
 const t=i/25,ramp=(a,d)=>smooth((t-a)/d),m=ramp(1.12,.24)-ramp(4.42,.24),o=ramp(1.36,.32)-ramp(4.12,.3),lap=t>=2.88,
 L=151-57*o,R=341+48*m+77*o,T=32,H=54+143*o,r=27+8*o,cx=383-25*m,cy=59,
 rad=25+2*(ramp(1,.12)-ramp(1.12,.2))-8*m
 for(let y=26;y<T+H+7;y++)for(let x=85;x<473;x++){
 let a=Math.max(L+r-x,x-R+r),b=Math.max(T+r-y,y-T-H+r),
 d=Math.hypot(Math.max(a,0),Math.max(b,0))+Math.min(Math.max(a,b),0)-r,
 f=Math.hypot(x-cx,y-cy)-rad,q=24+12*Math.sin(m*Math.PI)
 let dist=Math.min(d,f)-Math.max(q-Math.abs(d-f),0)**2/(4*q)
 if(dist<0)P[y*w+x]=0;else if(dist<.7)P[y*w+x]=22;else if(dist<3&&y>cy)P[y*w+x]=16
 }
 let Y=59+8*o,sz=32+10*o
 land(L+13+8*o,Y-sz/2,sz,sz)
 txt('ORBIT',L+57+21*o,Y-11,1,2);txt('MIRA',L+58+21*o,Y+5,2)
 for(let j=0;j<7;j++){let l=12+8*Math.sin(t*10+j*.8);box(L+141+112*o+j*4,Y-l/2,2,l,1,9)}
 let X=cx+66*o
 arc(X,Y+1,12+o,1,6,2.6);arc(X,Y+1,12+o,.42+t/60,3,2.6)
 box(X-3,Y-16,6,3,1,3);box(X+9,Y-11,4,3,1,3)
 let ang=t*1.9
 for(let j=0;j<9;j++)dot(X+j*Math.sin(ang),Y+1-j*Math.cos(ang),1,3)
 dot(X,Y+1,2,3)
 if(o>.52){
 clip=[L+5,T+5,R-5,Math.floor(T+H-13)]
 let z=10*(1-o)
 box(L+20,101+z,R-L-40,1,0,5)
 clock(200,147+z,1220+i*4,.94)
 pill(325,148+z,66,'LAP',t>=2.8&&t<3.04?3:6,t>=2.8&&t<3.04?0:3)
 pill(405,148+z,74,'PAUSE',7,0)
 box(116,181+z,327,1,0,5)
 txt(lap?'LAP 02':'LAP 01',119,200+z,lap?4:3)
 txt(lap?'00:15.72':'00:08.00',378,200+z,1)
 clip=[0,0,w,h]
 }
 let a=ramp(.53,.54),b=ramp(1.62,.88),e=ramp(3.62,.58)
 let x=Math.round(389+96*(1-a)-69*b+165*e),y=Math.round(67+96*(1-a)+78*b+18*e+4*(ramp(2.77,.1)-ramp(2.87,.1)))
 if(t>.53&&t<4.2){
 for(let j=0;j<16;j++)box(x-1,y+j-1,3+Math.floor(.7*j),3,0,0)
 for(let j=0;j<15;j++)box(x,y+j,1+Math.floor(.7*j),1,0,1)
 }
 frame(4)
}
write(59);let b64='',A='ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789+/'
for(let i=0;i<out.length;i+=3){let z=(out[i]<<16)|(out[i+1]<<8)|out[i+2];b64+=A[z>>18]+A[(z>>12)&63]+(i+1<out.length?A[(z>>6)&63]:'=')+(i+2<out.length?A[z&63]:'=')}
return 'data:image/gif;base64,'+b64
}
require('node:fs').writeFileSync(__dirname+'/Orb.gif',Buffer.from(render().split(',')[1],'base64'))
