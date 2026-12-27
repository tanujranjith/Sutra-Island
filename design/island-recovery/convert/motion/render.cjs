const render=(k,still)=>{
const w=760,h=342,P=new Uint8Array(w*h),out=[],write=(...a)=>{for(const b of a)out.push(b&255)},u=x=>write(x,x>>8),str=s=>write(...Array.from(s,c=>c.charCodeAt(0)))
str("GIF89a");u(w);u(h);write(0xf5,0,0)

let pal=[]
for(let i=0;i<32;i++)pal.push([8.2*i,8.2*i,8.2*i])
for(let i=0;i<16;i++)pal.push([116*i/15,236*i/15,211*i/15])
for(let c of "aebddb c5cfe5 d8dcec e8e3ef f1e8ea fff9f1 b7b7d4 a0a3c4 868fb7 717ca8 586895 435682 304269 223457 192947 000000".split(" "))pal.push(c.match(/../g).map(x=>parseInt(x,16)))
for(let c of pal)write(...c)
write(33,255,11);str('NETSCAPE2.0');write(3,1,0,0,0)
for(let x=0;x<w;x++)for(let y=0;y<h;y++){
 let c=48+Math.max(0,Math.min(4,Math.floor((y+15*Math.sin(x/180))/47)))
 if((x-643)**2+(y-100)**2<30**2)c=53
 for(let j=0;j<9;j++)if(y>148+j*23+28*Math.cos(x/122+j*1.33)+11*Math.sin(x/51+j*.86)+3*Math.cos(x/16+j))c=54+j
 P[y*w+x]=c
}
let bg=P.slice()
function ink(i,c,a){
 if(a>=1){P[i]=c;return}
 let v=P[i];if(v>=48){if(a>.5)P[i]=c;return}
 if(c>=32)P[i]=32+Math.round((c-32)*a+(v>=32?v-32:v*.45)*(1-a))
 else P[i]=Math.round(c*a+(v>=32?(v-32)*1.8:v)*(1-a))
}
function rect(x,y,W,H,r,c){
 let x1=x+W,y1=y+H
 for(let j=Math.max(0,Math.floor(y));j<y1;j++){
 let d=Math.max(0,y+r-j-.5,j+.5-y1+r),l=r-Math.sqrt(Math.max(0,r*r-d*d)),a=x+l,b=x1-l
 if(b<=a)continue
 P.fill(c,j*w+Math.ceil(a),j*w+Math.floor(b))
 ink(j*w+Math.floor(a),c,Math.ceil(a)-a);ink(j*w+Math.floor(b),c,b-Math.floor(b))
 }}
function line(x,y,X,Y,r,c){
 let dx=X-x,dy=Y-y,len=dx*dx+dy*dy||1
 for(let j=Math.floor(Math.min(y,Y)-r-1);j<=Math.max(y,Y)+r+1;j++)for(let i=Math.floor(Math.min(x,X)-r-1);i<=Math.max(x,X)+r+1;i++){
 let p=Math.min(1,Math.max(0,((i-x)*dx+(j-y)*dy)/len)),a=r+.5-Math.sqrt((i-x-dx*p)**2+(j-y-dy*p)**2)
 if(a>0)ink(j*w+i,c,a)
 }}
let paths={
0:'5 0 Q0 0 0 8 Q0 16 5 16 Q10 16 10 8 Q10 0 5 0',
1:'1 3 6 0 6 16',2:'0 4 Q1 0 5 0 Q10 0 10 4 Q10 7 6 10 L0 16 10 16',
3:'0 3 Q1 0 5 0 Q10 0 10 4 Q10 8 4 8 Q10 8 10 12 Q10 16 5 16 Q1 16 0 13',
4:'8 16 8 0 0 11 11 11',5:'10 0 1 0 0 8 Q2 6 5 6 Q10 6 10 11 Q10 16 5 16 Q1 16 0 13',
8:'5 7.5 Q.5 7.5 .5 4 Q.5 0 5 0 Q9.5 0 9.5 4 Q9.5 7.5 5 7.5 Q0 7.5 0 12 Q0 16 5 16 Q10 16 10 12 Q10 7.5 5 7.5',
'.':'0 15.7 0 16',i:'1 5 1 16 M1 .5 1 .6',l:'1 0 1 16',n:'0 16 0 5 M0 10 Q0 5 5 5 Q9 5 9 10 L9 16',
c:'9 7 Q8 5 5 5 Q0 5 0 10.5 Q0 16 5 16 Q8 16 9 14',
h:'0 0 0 16 M0 10 Q0 5 5 5 Q9 5 9 10 L9 16',
e:'0 10 10 10 Q10 5 5 5 Q0 5 0 10.5 Q0 16 5 16 Q8 16 9 14',
s:'8 7 Q7 5 4 5 Q0 5 0 8 Q0 10 4 10.5 Q8 11 8 13 Q8 16 4 16 Q1 16 0 14',
m:'0 16 0 5 M0 10 Q0 5 4 5 Q8 5 8 10 L8 16 M8 10 Q8 5 12 5 Q16 5 16 10 L16 16',
t:'3 1 3 13 Q3 16 7 16 M0 5 7 5',r:'0 16 0 5 M0 10 Q0 5 6 5',
o:'5 5 Q0 5 0 10.5 Q0 16 5 16 Q10 16 10 10.5 Q10 5 5 5',
p:'0 5 0 21 M0 10.5 Q0 5 5 5 Q10 5 10 10.5 Q10 16 5 16 Q0 16 0 10.5',
y:'0 5 5 16 M10 5 5 16 Q3 21 0 21',d:'10 0 10 16 M10 10.5 Q10 5 5 5 Q0 5 0 10.5 Q0 16 5 16 Q10 16 10 10.5',
C:'12 3 Q10 0 7 0 Q0 0 0 8 Q0 16 7 16 Q10 16 12 13',
I:'1 0 1 16',M:'0 16 0 0 7 14 14 0 14 16',v:'0 5 5 16 10 5',L:'0 0 0 16 10 16',g:'10 5 10 16 Q10 21 5 21 Q2 21 1 19 M10 10.5 Q10 5 5 5 Q0 5 0 10.5 Q0 16 5 16 Q10 16 10 10.5'}
function label(x,y,s,z,c=31,weight=1){
 for(let ch of s){
 if(ch===' '){x+=7*z;continue}
 let a=paths[ch].replace(/([QML])/g,'$1 ').split(' '),X,Y,move=true
 while(a.length){
 let k=a[0];if(isNaN(+k))a.shift()
 let A=+a.shift(),B=+a.shift(),stroke=(u,v)=>{if(!move)line(x+X*z,y+Y*z,x+u*z,y+v*z,z*weight,c);X=u;Y=v;move=false}
 if(k==='M')move=true
 if(k==='Q'){let U=+a.shift(),V=+a.shift(),ox=X,oy=Y
 for(let j=1;j<=8;j++){let p=j/8,q=1-p;stroke(q*q*ox+2*p*q*A+p*p*U,q*q*oy+2*p*q*B+p*p*V)}}
 else stroke(A,B)
 }
 x+=z*({i:6,l:6,'.':5,m:20,C:16,I:6,M:18,r:10,t:10,s:12,n:13,c:13,h:13}[ch]||14)
 }return x}
let prev;function frame(delay){let x=w,y=h,r=0,z=0;for(let j=0;j<w*h;j++)if(!prev||P[j]!=prev[j]){x=Math.min(x,j%w);r=Math.max(r,j%w);y=Math.min(y,j/w|0);z=Math.max(z,j/w|0)}let last=prev;prev=P.slice();if(x>r){x=y=0}let S=[];for(let j=y;j<=z;j++)for(let i=x;i<=r;i++)S.push(last&&last[j*w+i]===P[j*w+i]?63:P[j*w+i]);
write(33,249,4,5);u(delay);write(63,0,44);u(x);u(y);u(r-x+1);u(z-y+1);write(0,6)
let bytes=[],bits=0,n=0,dict=new Map(),next=66,size=7
function code(v){bits|=v<<n;n+=size;while(n>=8){bytes.push(bits&255);bits>>>=8;n-=8}}
code(64);let a=S[0];for(let i=1;i<S.length;i++){let b=S[i],key=a*64+b,hit=dict.get(key);if(hit!==undefined){a=hit;continue}code(a);if(next===1<<size)size++;dict.set(key,next++);if(next===4000){code(64);dict.clear();size=7;next=66}a=b}
code(a);if(next===1<<size)size++;code(65);if(n)bytes.push(bits);for(let i=0;i<bytes.length;i+=255){let q=bytes.slice(i,i+255);write(q.length,...q)}write(0)}
function smooth(t){t=Math.max(0,Math.min(1,t));return t*t*(3-2*t)}

function swap(x,y){for(let a of [-1,1]){line(x-14*a,y+6*a,x+14*a,y+6*a,1.6,47);line(x-14*a,y+6*a,x-7*a,y+13*a,1.6,47)}}
function down(x,y){line(x-5,y-2,x,y+3,1.3,17);line(x,y+3,x+5,y-2,1.3,17)}
for(let idx=0;idx<150;idx++){let i=(idx+60)%150;
 if(still!=null&&i!==still)continue
 P.set(bg)
 let t=i/25,R=(x,d)=>smooth((t-x)/d),o=R(.64,.36)-R(5.03,.32),W=240+([604,460,490,570][k]-240)*o,H=66+([128,240,278,213][k]-66)*o,L=380-W/2,T=27,
 full=i>=46,done=i>=90,n=full?'12':'1',d=full?'30.48':'2.54',cx=[601,524,548,577][k],cy=[91,207,147,188][k]
 rect(L,T+5,W,H,33,57);rect(L,T,W,H,33,0)
 if(o<.48){swap(308,60);label(348,49,'Convert',1.32)}
 else{
 let shell=P.slice()
 function input(x,y,size){
 let q=label(x,y,n,size,31,1.07)
 if(t<2.55&&i%16<11)rect(q+3,y-4,2,16*size+9,1,47)}
 function copy(){
 let b=R(3.48,.12)-R(3.6,.18)
 rect(cx-56+3*b,cy-24+2*b,112-6*b,48-4*b,24,done?47:t>3.31?46:43)
 if(done){line(cx-39,cy,cx-34,cy+5,1.6,0);line(cx-34,cy+5,cx-26,cy-5,1.6,0);label(cx-18,cy-7,'Copied',.85,0,1.22)}
 else label(cx-26,cy-9,'Copy',.94,0,1.24)}
 if(k===0){
 label(114,51,'Inches',.94,20);down(198,60);input(114,83,2.6)
 swap(264,91);label(330,51,'Centimeters',.94,20);down(482,60);label(330,83,d,2.6,47);copy()
 }
 if(k===1){
 rect(170,47,420,84,24,3);input(193,68,2.55);label(468,79,'Inches',1.02,24);down(561,88)
 rect(184,152,330,1,0,5);rect(519,133,59,40,20,0);swap(548,152)
 label(190,172,'Centimeters',.92,20);label(190,201,d,2.6,47);copy()
 }
 if(k===2){
 input(169,54,2.36);label(465,64,'Inches',1.04,24);down(575,73)
 rect(154,113,452,68,20,34);label(172,131,d,1.96,47);label(343,138,'cm',1.18,47);copy()
 label(171,201,full?'304.8':'25.4',1.52);label(343,206,'Millimeters',.92,21)
 rect(169,242,418,1,0,5)
 label(171,258,full?'0.3048':'0.0254',1.52);label(343,261,'Meters',.92,21)
 }
 if(k===3){
 input(135,55,2.16);label(215,68,'in',1.08,20);swap(330,73);label(403,55,d,2.16,47);label(581,68,'cm',1.08,20)
 let v=1+11*R(1.84,.56)
 for(let j=0;j<=75;j++){let X=133+j*6.55,l=j%5?10:23;rect(X,143-l,2,l,1,j<=5*v?45:10)}
 let x=134+v*32.75;line(x,113,x,146,1.8,47);line(x,113,x,113,4.5,47)
 label(134,180,'1 in',.98,23);line(191,189,213,189,1.2,16);line(207,183,213,189,1.2,16);line(207,195,213,189,1.2,16);label(231,180,'2.54 cm',.98,23);copy()
 }
 for(let y=T+Math.round(H)-12;y<h;y++)P.set(shell.subarray(y*w,(y+1)*w),y*w)
 }
 let a=R(0,.64),b=R(.88,.61),f=R(2.54,.89),e=R(4.38,.7),
 x=424+148*(1-a)-223*b+(cx-176)*f+(578-cx)*e+43*R(3.62,.31),y=67+161*(1-a)+27*b+(cy-89)*f+(230-cy)*e+28*R(3.62,.31)+17*Math.sin(f*Math.PI)
 if(i>0&&t<5.1&&(t<1.45||t>2.54)){
 let p=[[0,0],[1,25],[7,19],[12,29],[17,26],[12,17],[21,16],[0,0]]
 for(let j=1;j<p.length;j++)line(x+p[j-1][0],y+p[j-1][1],x+p[j][0],y+p[j][1],2.2,0)
 for(let j=1;j<p.length;j++)for(let u=0;u<=30;u++){let a=u/30;line(x+8,y+14,x+p[j-1][0]*a+p[j][0]*(1-a),y+p[j-1][1]*a+p[j][1]*(1-a),.62,31)}
 }
 if(still!=null)return {P,pal,w,h}
 frame(4)
}
write(59);let b64='',A='ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789+/'
for(let i=0;i<out.length;i+=3){let z=(out[i]<<16)|(out[i+1]<<8)|out[i+2];b64+=A[z>>18]+A[(z>>12)&63]+(i+1<out.length?A[(z>>6)&63]:'=')+(i+2<out.length?A[z&63]:'=')}
return 'data:image/gif;base64,'+b64
}
for(let i=0;i<4;i++)require("node:fs").writeFileSync(__dirname+"/"+'ABCD'[i]+".gif",Buffer.from(render(i).split(',')[1],"base64"))
