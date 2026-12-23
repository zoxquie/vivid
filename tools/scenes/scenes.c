// Five made-up game scenes, ray marched: gcc -O3 -march=native -ffast-math -fopenmp scenes.c -o scenes -lm
#include <math.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
typedef struct{float x,y,z;}V;
static inline V v(float x,float y,float z){V r={x,y,z};return r;}
static inline V add(V a,V b){return v(a.x+b.x,a.y+b.y,a.z+b.z);}static inline V sub(V a,V b){return v(a.x-b.x,a.y-b.y,a.z-b.z);}static inline V mul(V a,float k){return v(a.x*k,a.y*k,a.z*k);}static inline V had(V a,V b){return v(a.x*b.x,a.y*b.y,a.z*b.z);}
static inline float dot(V a,V b){return a.x*b.x+a.y*b.y+a.z*b.z;}static inline float len(V a){return sqrtf(dot(a,a));}static inline V nrm(V a){return mul(a,1/(len(a)+1e-9f));}static inline V cross(V a,V b){return v(a.y*b.z-a.z*b.y,a.z*b.x-a.x*b.z,a.x*b.y-a.y*b.x);}
static inline V mixv(V a,V b,float t){return add(mul(a,1-t),mul(b,t));}static inline float cl(float x,float a,float b){return x<a?a:x>b?b:x;}static inline float mx(float a,float b){return a>b?a:b;}static inline float mn(float a,float b){return a<b?a:b;}
static inline float ss(float a,float b,float x){x=cl((x-a)/(b-a),0,1);return x*x*(3-2*x);}static inline float fr(float x){return x-floorf(x);}static inline float mixf(float a,float b,float t){return a+(b-a)*t;}
static inline float h3(float x,float y,float z){unsigned a=(unsigned)(int)floorf(x)*374761393u+(unsigned)(int)floorf(y)*668265263u+(unsigned)(int)floorf(z)*2147483647u;a=(a^(a>>13))*1274126177u;a^=a>>16;return (a&0xffffff)/16777216.f;}
static float n3(V p){float ix=floorf(p.x),iy=floorf(p.y),iz=floorf(p.z),x=p.x-ix,y=p.y-iy,z=p.z-iz;x=x*x*(3-2*x);y=y*y*(3-2*y);z=z*z*(3-2*z);
#define H(a,b,c) h3(ix+a,iy+b,iz+c)
return mixf(mixf(mixf(H(0,0,0),H(1,0,0),x),mixf(H(0,1,0),H(1,1,0),x),y),mixf(mixf(H(0,0,1),H(1,0,1),x),mixf(H(0,1,1),H(1,1,1),x),y),z);}
static float fbm(V p,int o){float s=0,a=.5f;for(int i=0;i<o;i++){s+=a*n3(p);p=v(p.x*1.6f+p.z*1.2f+7.1f,p.y*2.03f+3.3f,p.z*1.6f-p.x*1.2f+1.7f);a*=.5f;}return s;}
static inline float box(V p,V b,float r){float x=fabsf(p.x)-b.x+r,y=fabsf(p.y)-b.y+r,z=fabsf(p.z)-b.z+r;return len(v(mx(x,0),mx(y,0),mx(z,0)))+mn(mx(x,mx(y,z)),0)-r;}
static inline float cyl(V p,float r,float h){float d=hypotf(p.x,p.z)-r,e=fabsf(p.y)-h;return mn(mx(d,e),0)+hypotf(mx(d,0),mx(e,0));}
static inline float cap(V p,V a,V b,float r){V pa=sub(p,a),ba=sub(b,a);float h=cl(dot(pa,ba)/dot(ba,ba),0,1);return len(sub(pa,mul(ba,h)))-r;}
static inline float cone(V p,float r,float h){float d=hypotf(p.x,p.z),k=r/h;float q=(d-(h-p.y)*k)/sqrtf(1+k*k);return mx(q,-p.y);}
static int S;static __thread int M;
#define U(d_,m_) {float _d=(d_);if(_d<d){d=_d;M=m_;}}
static float person(V p){p.y-=0;float d=cap(p,v(-.13f,.08f,0),v(-.09f,.85f,0),.085f);d=mn(d,cap(p,v(.13f,.08f,.05f),v(.09f,.85f,0),.085f));d=mn(d,cap(p,v(0,.95f,0),v(0,1.38f,0),.17f));d=mn(d,cap(p,v(-.2f,1.4f,0),v(-.3f,.95f,.06f),.06f));d=mn(d,cap(p,v(.2f,1.4f,0),v(.28f,1.05f,.18f),.06f));return mn(d,len(sub(p,v(0,1.69f,0)))-.125f);}
static float terr(float x,float z){return fbm(v(x,0,z),7);}
static float road(float z){return 7*sinf(z*.021f)+z*z*.0011f;}
static V TP[80];static float TS[80];static int TN;static float land(float x,float z){float rr=hypotf(x-16,z-70);float h=-3+13*expf(-rr*rr/520)+(terr(x*.05f,z*.05f)-.5f)*9+3.2f*expf(-powf((z+4)/11,2))+3.2f*expf(-powf((x+9)/7,2))*expf(-powf((z-6)/9,2));if(z>105)h+=(z-105)*.32f*terr(x*.03f,z*.03f+4);return h;}
static float map(V p){float d=1e9f;M=0;
 if(S==0){ // an old corridor
  float w=2.0f,hh=2.9f;U(p.y+.004f*fbm(mul(p,3),2),1);U(hh-p.y,2);
  float zc=fr(p.z/6)*6-3,id=floorf(p.z/6);float wall=w-fabsf(p.x);float door=box(v(fabsf(p.x)-w,p.y-1.1f,zc),v(.5f,1.12f,.62f),.01f);wall=mx(wall,-door);U(wall,3);
  float back=fabsf(p.x)-(w+.32f);U(mx(-back+.0f,0)+(back>0?0:0)+ (back<0? -back:0)+0.0f,4);
  if(h3(id,p.x>0?1:0,3)>.35f){float a=h3(id,p.x>0?1:0,5)*1.0f;V q=v(fabsf(p.x)-w-.05f,p.y-1.1f,zc+.6f);float c=cosf(a),s=sinf(a);V r=v(q.x*c+q.z*s,q.y,-q.x*s+q.z*c);U(box(sub(r,v(0,0,.6f)),v(.035f,1.1f,.6f),.01f),5);}
  float fram=mx(box(v(fabsf(p.x)-w,p.y-1.1f,zc),v(.06f,1.22f,.74f),.01f),-box(v(fabsf(p.x)-w,p.y-1.05f,zc),v(.2f,1.13f,.62f),.01f));U(fram,6);
  U(cap(v(p.x+1.55f,p.y-2.62f,0),v(0,0,0),v(0,.0001f,0),.09f),7);U(cap(v(p.x+1.25f,p.y-2.7f,0),v(0,0,0),v(0,.0001f,0),.05f),7);U(cap(v(p.x-1.7f,p.y-2.55f,0),v(0,0,0),v(0,.0001f,0),.07f),7);
  float lz=fr((p.z+1)/5)*5-2.5f;U(box(v(p.x,p.y-2.86f,lz),v(.14f,.05f,.62f),.02f),(floorf((p.z+1)/5)==4)?9:8);
  {V q=sub(p,v(-1.1f,0,6.4f));float c=.93f,s=.36f;V r=v(q.x*c-q.z*s,q.y,q.x*s+q.z*c);float b=box(sub(r,v(0,.62f,0)),v(.42f,.05f,.95f),.04f);b=mn(b,box(v(fabsf(r.x)-.38f,r.y-.32f,fabsf(r.z)-.85f),v(.02f,.32f,.02f),.005f));b=mn(b,box(sub(r,v(0,.85f,-.93f)),v(.42f,.24f,.02f),.02f));U(b,7);U(box(sub(r,v(0,.7f,.06f)),v(.39f,.06f,.85f),.05f),10);}
  {V q=sub(p,v(1.25f,0,9.4f));float s=.25f;U(box(v(q.x*.9f+q.z*.43f,q.y-s,q.z*.9f-q.x*.43f),v(.3f,s,.36f),.02f),5);U(box(v(q.x*.98f-q.z*.2f+.05f,q.y-s*2-.17f,q.z*.98f+q.x*.2f),v(.22f,.17f,.25f),.02f),5);}
  U(person(sub(p,v(.42f,0,15.2f))),11);U(29.5f-p.z,3);}
 else if(S==1){ // a training yard at noon
  U(p.y,1);
  U(box(sub(p,v(-7.5f,2.6f,14)),v(3.4f,2.6f,7),.02f),2);{V q=sub(p,v(-4.1f,1.35f,12.2f));float b=box(q,v(.5f,1.35f,.95f),.01f);if(-b>d){d=-b;M=2;}}{V q=v(p.x+4.1f,p.y-3.7f,fr((p.z-8)/3.2f)*3.2f-1.6f);float b=box(q,v(.25f,.5f,.62f),.01f);if(p.z>8&&p.z<20.5f&&-b>d){d=-b;M=12;}}
  U(box(sub(p,v(-7.5f,5.35f,14)),v(3.65f,.16f,7.25f),.03f),3);
  U(box(sub(p,v(9.6f,2.1f,17)),v(3.2f,2.1f,5),.02f),2);U(box(sub(p,v(9.6f,4.3f,17)),v(3.4f,.14f,5.2f),.02f),3);
  {V q=sub(p,v(2.5f,1.3f,15.5f));float c=.97f,s=.24f;V r=v(q.x*c-q.z*s,q.y,q.x*s+q.z*c);float rib=.035f*(.5f+.5f*sinf(r.x*26))*(fabsf(r.z)>1.0f)+.035f*(.5f+.5f*sinf(r.z*26))*(fabsf(r.x)>2.8f);U(box(r,v(2.95f,1.3f,1.2f),.03f)+rib*.8f,4);r.y-=2.62f;r.x+=1.0f;U(box(r,v(2.95f,1.3f,1.2f),.03f)+rib*.8f,5);}
  {V q=sub(p,v(-1.9f,.55f,8.6f));U(box(v(q.x*.94f+q.z*.34f,q.y,q.z*.94f-q.x*.34f),v(.55f,.55f,.55f),.02f),6);q=sub(p,v(-2.75f,.45f,9.9f));U(box(v(q.x*.8f-q.z*.6f,q.y,q.z*.8f+q.x*.6f),v(.45f,.45f,.45f),.02f),6);q=sub(p,v(-1.8f,1.45f,8.7f));U(box(v(q.x*.99f+q.z*.1f,q.y,q.z*.99f-q.x*.1f),v(.35f,.35f,.35f),.02f),6);}
  for(int i=0;i<3;i++){V q=sub(p,v(4.6f+i*1.55f,.42f,9.2f+i*.25f));float b=mx(box(q,v(.72f,.42f,.24f),.05f),(fabsf(q.z)-.10f-(.42f-q.y)*.22f));U(b,7);}
  U(cyl(sub(p,v(5.2f,.46f,12.0f)),.3f,.46f)-.01f+.008f*(sinf(p.y*22)>.6f),8);U(cyl(sub(p,v(5.95f,.46f,12.3f)),.3f,.46f)-.01f,9);
  U(box(sub(p,v(1,3.5f,29)),v(26,3.5f,.4f),.02f),2);for(int i=0;i<2;i++){U(cyl(sub(p,v(i?14:-2.6f,4.5f,26)),.12f,4.5f),10);}
  {V q=sub(p,v(-2.6f,9.05f,26));U(box(q,v(1.1f,.35f,.2f),.03f),10);}
  U(person(sub(p,v(-4.85f,0,12.35f))),11);U(person(sub(p,v(1.0f,0,22.5f))),11);}
 else if(S==2){ // a mountain road at sunset
  float c=road(p.z),x=p.x-c;float side=mx(fabsf(x)-7.5f,0);float h=side>0?(x>0?-side*.55f:side*.62f)+(terr(p.x*.12f,p.z*.12f)-.5f)*mn(side*.9f,9):0;if(x<0)h=mn(h,24+6*terr(p.x*.05f,p.z*.05f));float t=(p.y-h)*.55f;U(t,fabsf(x)<5.2f?1:2);
  float rz=fr(p.z/2.4f)*2.4f-1.2f;if(p.z>-4){U(box(v(x-6.4f,p.y-.62f,0),v(.05f,.17f,1e3f),.03f),3);U(box(v(x-6.45f,p.y-.35f,rz),v(.06f,.36f,.06f),.01f),3);U(box(v(x+6.4f,p.y-.62f,0),v(.05f,.17f,1e3f),.03f),3);U(box(v(x+6.45f,p.y-.35f,rz),v(.06f,.36f,.06f),.01f),3);}
  {float cz=11.5f;V q=sub(p,v(road(cz)+1.7f,0,cz));float a=.10f,ca=cosf(a),sa=sinf(a);V r=v(q.x*ca-q.z*sa,q.y,q.x*sa+q.z*ca);
   float yy=r.y;float body=box(sub(r,v(0,.62f,0)),v(.98f-.10f*ss(.5f,.95f,yy),.30f,2.2f),.20f);float cab=box(sub(r,v(0,1.02f,.05f)),v(.80f-.42f*(yy-.85f),.30f,1.12f-.9f*(yy-.85f)),.12f)*.8f;float k=.12f,hh=cl(.5f+.5f*(cab-body)/k,0,1);float glass=cab;float car=mixf(cab,body,hh)-k*hh*(1-hh);
   V wq=v(fabsf(r.x)-.86f,r.y-.36f,fabsf(r.z)-1.38f);float arch=hypotf(wq.y,wq.z)-.43f;if(fabsf(r.x)>.6f)car=mx(car,-arch);U(car*.85f,yy>.93f&&glass<.03f&&yy<1.24f?5:4);
   float wh=mx(hypotf(wq.y,wq.z)-.36f,fabsf(wq.x)-.13f);U(wh,6);U(box(sub(r,v(0,1.12f,-2.02f)),v(.86f,.025f,.17f),.02f),4);U(box(v(fabsf(r.x)-.66f,r.y-1.0f,r.z+2.02f),v(.03f,.12f,.08f),.01f),4);U(box(v(fabsf(r.x)-.62f,r.y-.76f,r.z+2.17f),v(.25f,.055f,.05f),.02f),7);U(box(sub(r,v(0,.42f,-2.16f)),v(.7f,.10f,.05f),.03f),6);}
 }
 else if(S==3){ // a castle over a lake
  float h=land(p.x,p.z);float t=(p.y-h)*.5f;U(t,1);U(p.y+1.2f,2);
  V q=sub(p,v(16,10.2f,70));if(len(q)<40){float b=box(sub(q,v(0,2.2f,0)),v(8,3.4f,6.5f),.1f);U(b,3);float cr=mx(box(sub(q,v(0,5.9f,0)),v(8.2f,.55f,6.7f),.05f),-(fabsf(fr(q.x/1.1f)-.5f)*1.1f-.25f)*( (fabsf(q.z)>6.2f)?1:-1e3f) );U(cr,3);
   static const float T[6][5]={{-8,-6.5f,1.7f,7.6f,3.6f},{8,-6.5f,1.7f,8.6f,3.9f},{-8,6.5f,1.7f,9.0f,3.8f},{8,6.5f,1.6f,7.8f,3.4f},{-1.6f,1.5f,2.5f,13.5f,6.0f},{3.4f,-1.2f,1.5f,10.6f,4.6f}};for(int i=0;i<6;i++){V r=sub(q,v(T[i][0],T[i][3]/2-1,T[i][1]));U(cyl(r,T[i][2],T[i][3]/2+1),3);r.y-=T[i][3]/2+1;U(cone(r,T[i][2]*1.28f,T[i][4]),4);}
   U(box(sub(q,v(-1.6f,3.8f,.5f)),v(3.4f,5,3.0f),.05f),3);}
  for(int i=0;i<TN;i++){V r=sub(p,TP[i]);float dd=mx(fabsf(r.x),fabsf(r.z));if(dd>3.4f){if(dd-2.2f<d)U(dd-2.2f,5);continue;}float s=TS[i];r=mul(r,1/s);float n=.16f*sinf(r.x*9+i)*sinf(r.y*8)*sinf(r.z*9);float tr=cone(sub(r,v(0,.9f,0)),1.5f,2.6f);tr=mn(tr,cone(sub(r,v(0,2.3f,0)),1.2f,2.3f));tr=mn(tr,cone(sub(r,v(0,3.6f,0)),.85f,2.0f));U((tr+n)*s*.7f,5);U(cyl(sub(r,v(0,.5f,0)),.16f,.7f)*s,6);}
 }
 else { // a wet street full of signs
  U(p.y,1);float side=p.x>0?1:-1;float id=floorf(p.z/8),zc=fr(p.z/8)*8-4;float dep=.9f*h3(id,side,1);float hh=9+16*h3(id,side,2);float b=box(v(fabsf(p.x)-9.5f-dep,p.y-hh/2,zc),v(4,hh/2,3.96f),.03f);
  float wy=fr(p.y/2.6f)*2.6f-1.3f,wz=fr(zc/1.9f+.5f)*1.9f-.95f;if(p.y>4.2f&&p.y<hh-1){float w=box(v(fabsf(p.x)-5.5f-dep,wy,wz),v(.12f,.72f,.6f),.01f);b=mx(b,-w);}U(b,2);U(box(v(fabsf(p.x)-5.62f-dep,p.y-5,zc),v(.03f,60,3.9f),0)+.0f,3);
  U(box(v(fabsf(p.x)-5.2f,p.y-.08f,0),v(1.3f,.08f,1e3f),.02f),4);
  for(int k=0;k<2;k++){float a=h3(id,side,11+k);if(a>.25f){float y=3.4f+k*3.1f+1.2f*h3(id,side,13+k),w=.5f+.45f*h3(id,side,15+k),h=.7f+1.3f*h3(id,side,17+k);float z=zc-2.2f+4.2f*h3(id,side,19+k);U(box(v(fabsf(p.x)-4.7f-dep,p.y-y,z),v(w,h,.09f),.03f),20+k);}}
  U(box(v(fabsf(p.x)-5.25f-dep,p.y-2.95f,zc),v(.55f,.07f,3.4f),.02f),5);U(box(v(fabsf(p.x)-5.52f-dep,p.y-1.4f,zc),v(.06f,1.1f,3.0f),.01f),22);
  {float lz=fr((p.z+3)/16)*16-8;U(cyl(v(fabsf(p.x)-4.2f,p.y-2.6f,lz),.06f,2.6f),5);U(box(v(fabsf(p.x)-3.7f,p.y-5.2f,lz),v(.55f,.05f,.1f),.02f),5);}
  {float cz=p.z-13;float cab;V r=v(p.x+3.0f,p.y,cz);U(box(sub(r,v(0,.62f,0)),v(.92f,.32f,2.1f),.2f),6);cab=box(sub(r,v(0,1.05f,-.1f)),v(.76f,.32f,1.05f),.2f);U(cab,7);U(mx(hypotf(r.y-.33f,fabsf(r.z)-1.35f)-.33f,fabsf(fabsf(r.x)-.8f)-.13f),5);U(box(v(fabsf(r.x)-.62f,r.y-.75f,r.z+2.06f),v(.22f,.05f,.06f),.02f),8);}
  U(person(sub(p,v(1.35f,0,15.5f))),9);U(person(sub(p,v(4.3f,.16f,9.2f))),9);
  for(int k=0;k<3;k++){float z=18+k*11;float sag=6.6f+k*.5f+p.x*p.x*.02f;U(hypotf(p.y-sag,p.z-z)-.02f,5);}
 }
 return d;}
static V normal(V p,float e){float a=map(v(p.x+e,p.y-e,p.z-e)),b=map(v(p.x-e,p.y-e,p.z+e)),c=map(v(p.x-e,p.y+e,p.z-e)),d=map(v(p.x+e,p.y+e,p.z+e));return nrm(v(a-b-c+d,-a-b+c+d,-a+b-c+d));}
static float march(V o,V d,float mxt,int st){float t=.02f;for(int i=0;i<st;i++){float h=map(add(o,mul(d,t)));if(h<.0006f*t+.0004f)return t;t+=h;if(t>mxt)return -1;}return t<mxt?t:-1;}
static float shadow(V o,V d,float mxt,float k){float r=1,t=.03f;for(int i=0;i<90;i++){float h=map(add(o,mul(d,t)));if(h<.0008f)return 0;r=mn(r,k*h/t);t+=cl(h,.02f,2.5f);if(t>mxt)break;}return r;}
static float ao(V p,V n){float o=0,s=1;for(int i=1;i<6;i++){float h=.05f*i*i*.6f;o+=(h-map(add(p,mul(n,h))))*s;s*=.6f;}return cl(1-1.5f*o,0,1);}
static V SUN;
static V sky(V d){
 if(S==1){V c=mixv(v(.62f,.78f,.95f),v(.16f,.38f,.78f),powf(mx(d.y,0),.55f));float t=8/mx(d.y,.02f);float n=fbm(v(d.x*t*.12f,2,d.z*t*.12f),6);c=mixv(c,v(1,1,1),ss(.50f,.78f,n)*ss(.02f,.25f,d.y)*.8f);return add(c,mul(v(1,.9f,.7f),powf(mx(dot(d,SUN),0),300)*3));}
 if(S==2){float u=mx(d.y,0),s=mx(dot(d,SUN),0);V c=mixv(v(1.25f,.52f,.20f),v(.20f,.20f,.42f),ss(0,.42f,u));c=mixv(c,v(1.5f,.80f,.32f),powf(s,6)*.7f);float t=6/(u+.06f);float n=fbm(v(d.x*t*.22f,1,d.z*t*.09f),6);V cc=mixv(v(1.25f,.42f,.24f),v(.32f,.18f,.32f),ss(.05f,.4f,u));c=mixv(c,cc,ss(.44f,.70f,n)*.85f*ss(.01f,.08f,u));return add(c,add(mul(v(1.6f,1.05f,.55f),ss(.9990f,.9995f,s)*3),mul(v(1.3f,.6f,.2f),powf(s,60)*.8f)));}
 if(S==3){float u=mx(d.y,0),s=mx(dot(d,SUN),0);V c=mixv(v(1.12f,.72f,.44f),v(.26f,.42f,.70f),ss(0,.36f,u));c=mixv(c,v(1.35f,.95f,.55f),powf(s,8)*.75f);float t=6/(u+.08f);float n=fbm(v(d.x*t*.17f+3,1,d.z*t*.13f),7);c=mixv(c,mixv(v(1.25f,.86f,.62f),v(.62f,.58f,.70f),ss(.0f,.4f,u)),ss(.46f,.72f,n)*.85f*ss(.01f,.1f,u));return add(c,mul(v(1.5f,1.1f,.6f),powf(s,900)*4+powf(s,40)*.35f));}
 return S==4?mixv(v(.10f,.05f,.13f),v(.015f,.015f,.04f),ss(0,.6f,d.y)):v(.0f,.0f,.0f);}
static V neon(float id,float side,int k){float a=h3(id,side,31+k);return a<.28f?v(1,.10f,.45f):a<.52f?v(.08f,.75f,1):a<.70f?v(1,.42f,.08f):a<.85f?v(.55f,.18f,1):v(.15f,1,.55f);}
static float glyph(float x,float y,float s){float gx=fr(x*3),gy=fr(y*4);return (h3(floorf(x*9),floorf(y*12),s)>.45f)&&gx>.12f&&gx<.88f&&gy>.14f&&gy<.86f?1:.0f;}
static V shade(V o,V d,int dep);
static V tracec(V o,V d,int dep,float far){return shade(o,d,dep);}
static V shade(V o,V d,int dep){float far=S==0?46:S==3?420:S==2?300:90;float t=march(o,d,far,S==3||S==2?420:260);V bg=sky(d);if(t<0){if(S==4)return bg;if(S==0)return v(0,0,0);return bg;}
 V p=add(o,mul(d,t));map(p);int m=M;V n=normal(p,.0012f+t*.0006f);V al=v(.5f,.5f,.5f),em=v(0,0,0);float ref=0,rough=0;float g=fbm(mul(p,2.3f),5),fine=n3(mul(p,24));
 if(S==0){float dirt=ss(.42f,.75f,fbm(v(p.x*.9f,p.y*.7f,p.z*.6f),5));switch(m){
  case 1:{float tx=fr(p.x*1.6f),tz=fr(p.z*1.6f);float gr=(tx<.03f||tz<.03f)?.45f:1;float ck=fmodf(floorf(p.x*1.6f)+floorf(p.z*1.6f)+100,2)?.27f:.17f;al=mul(v(.95f,1.0f,.92f),ck*gr*(1-.6f*dirt));ref=.10f+.30f*ss(.48f,.62f,fbm(v(p.x*.6f+3,0,p.z*.45f),4));break;}
  case 2:al=mul(v(.40f,.40f,.36f),1-.5f*dirt);break;case 3:case 4:{V up=v(.42f,.46f,.40f),lo=v(.13f,.27f,.24f);al=p.y<1.25f?lo:up;if(fabsf(p.y-1.25f)<.03f)al=v(.06f,.08f,.07f);float pe=ss(.55f,.60f,fbm(v(p.x*2+p.z*1.3f,p.y*1.6f,p.z*1.1f),6));al=mixv(al,v(.23f,.17f,.12f),pe*.85f);al=mul(al,(1-.55f*dirt)*(.6f+.4f*ss(0,.5f,p.y)));break;}
  case 5:al=mul(v(.30f,.20f,.12f),.6f+.7f*g);break;case 6:al=mul(v(.24f,.25f,.24f),1-.5f*dirt);break;case 7:al=mixv(v(.30f,.30f,.30f),v(.32f,.15f,.07f),ss(.45f,.6f,g));ref=.06f;break;case 8:al=v(.3f,.3f,.3f);break;case 9:em=v(5.0f,5.6f,4.6f);break;case 10:al=mul(v(.38f,.36f,.30f),.7f+.4f*g);break;default:al=v(.018f,.018f,.02f);}
  V L=v(0,2.72f,16.5f+5-.0f);L.z=20.5f;V c=mul(al,.0085f*(.5f+.5f*n.y)+.004f);
  struct{V p,c;float r;}l[3]={{L,{9.0f,10.2f,8.0f},40},{{3.4f,1.7f,9.0f},{3.2f,1.35f,.45f},9},{{0,1.5f,-.6f},{.55f,.62f,.75f},16}};
  for(int i=0;i<3;i++){V q=sub(l[i].p,p);float ds=len(q);V ld=mul(q,1/ds);float nl=mx(dot(n,ld),0);if(nl<=0||ds>l[i].r)continue;float sh=shadow(add(p,mul(n,.01f)),ld,ds-.15f,10);float at=1/(1+ds*ds*.55f);V hv=nrm(sub(ld,d));float sp=powf(mx(dot(n,hv),0),40)*(ref+.03f)*2;c=add(c,mul(had(add(al,v(sp,sp,sp)),l[i].c),nl*sh*at));}
  c=mul(c,.35f+.65f*ao(p,n));c=add(c,em);if(ref>.02f&&dep<1){V r=sub(d,mul(n,2*dot(d,n)));r=nrm(add(r,mul(v(fine-.5f,0,n3(mul(p,31))-.5f),.035f)));float fz=.25f+.75f*powf(1-mx(-dot(d,n),0),4);c=add(c,mul(shade(add(p,mul(n,.01f)),r,dep+1),ref*2.2f*fz));}
  float glow=0;for(int i=0;i<24;i++){float tt=t*(i+.5f)/24;V q=sub(L,add(o,mul(d,tt)));glow+=1/(1+dot(q,q)*1.4f);}glow*=t/24;c=add(c,mul(v(.050f,.058f,.046f),glow*1.4f));return c;}
 if(S==1){switch(m){case 1:{float gx=fr(p.x/3),gz=fr(p.z/3);al=mul(v(.56f,.53f,.48f),.82f+.25f*g);if(gx<.008f||gz<.008f)al=mul(al,.6f);al=mul(al,1-.25f*ss(.55f,.7f,fbm(v(p.x*.35f,1,p.z*.35f),5)));if(fabsf(p.x-1.0f)<.09f&&fr(p.z/1.7f)<.6f)al=v(.85f,.72f,.2f);break;}
  case 2:al=mul(v(.80f,.76f,.68f),.86f+.18f*g-.18f*ss(.6f,0,p.y)*g);if(p.y>.0f&&p.y<1.05f&&p.x<0)al=mul(v(.25f,.46f,.56f),.85f+.2f*g);break;case 12:al=v(.10f,.16f,.20f);ref=.35f;break;case 3:al=v(.36f,.35f,.34f);break;case 4:al=mul(v(.10f,.32f,.62f),.8f+.35f*g);break;case 5:al=mul(v(.86f,.32f,.07f),.8f+.35f*g);break;case 6:{al=mul(v(.56f,.38f,.20f),.7f+.5f*n3(v(p.x*3,p.y*22,p.z*3)));break;}case 7:al=mul(v(.62f,.61f,.58f),.8f+.3f*g);if(fr((p.x+p.y)*1.3f)<.5f&&p.y>.5f)al=v(.82f,.2f,.12f);break;case 8:al=mul(v(.72f,.12f,.08f),.8f+.3f*g);break;case 9:al=mul(v(.10f,.36f,.22f),.8f+.3f*g);break;case 10:al=v(.3f,.3f,.32f);break;default:al=v(.16f,.17f,.13f);if(p.y>1.0f&&p.y<1.45f)al=v(.09f,.10f,.10f);}
  float nl=mx(dot(n,SUN),0),sh=nl>0?shadow(add(p,mul(n,.012f)),SUN,60,24):0;float a=ao(p,n);if(m==11&&p.x<-4)a*=.6f;V c=mul(v(2.5f,2.25f,1.85f),nl*sh);c=add(c,mul(v(.42f,.56f,.80f),(.55f+.45f*n.y)*a*.72f));c=add(c,mul(v(.55f,.48f,.38f),mx(-n.y*.5f+.5f,0)*a*.28f));if(p.x<-4.15f&&p.x>-8&&m!=3&&p.y<2.71f&&p.z>11.2f&&p.z<13.2f)c=mul(c,.55f);c=had(c,al);if(ref>0&&dep<1){V r=sub(d,mul(n,2*dot(d,n)));c=add(c,mul(sky(r),ref));}return mixv(c,v(.72f,.82f,.92f),1-expf(-t*.0045f));}
 if(S==2){float x=p.x-road(p.z);if(m==1){al=mul(v(.075f,.075f,.085f),.75f+.6f*g);float ln=fabsf(fabsf(x)-4.7f);if(ln<.08f)al=v(.75f,.72f,.65f);if(fabsf(x)<.07f&&fr(p.z/5)<.5f)al=v(.8f,.62f,.2f);ref=.09f;}else if(m==2){float sl=n.y;al=mixv(mul(v(.30f,.20f,.15f),.6f+.8f*g),mul(v(.17f,.17f,.07f),.6f+.8f*g),ss(.72f,.88f,sl));}else if(m==3){al=v(.45f,.45f,.48f);ref=.15f;}else if(m==4){al=v(.62f,.05f,.04f);ref=.28f;}else if(m==5){al=v(.01f,.01f,.015f);ref=.5f;}else if(m==6)al=v(.02f,.02f,.02f);else if(m==7){em=v(4.5f,.25f,.10f);}
  float nl=mx(dot(n,SUN),0),sh=nl>0?shadow(add(p,mul(n,.02f)),SUN,70,14):0;float a=ao(p,n);V c=had(al,add(mul(v(3.4f,1.65f,.72f),nl*sh),mul(v(.42f,.36f,.55f),(.55f+.45f*n.y)*a)));if(ref>0&&dep<1){V r=sub(d,mul(n,2*dot(d,n)));if(r.y<.01f)r.y=.01f;float fz=ref+(1-ref)*powf(1-mx(-dot(d,n),0),5)*.8f;c=add(mul(c,1-fz*.6f),mul(m==1?({V q=sky(nrm(r));v(mn(q.x,1.7f),mn(q.y,1.15f),mn(q.z,.7f));}):shade(add(p,mul(n,.02f)),nrm(r),dep+1),fz));}c=add(c,em);if(m==1||m==2){V q=sub(p,v(road(11.5f)+1.7f,.7f,9.2f));c=add(c,had(al,mul(v(5,.3f,.12f),1/(1+dot(q,q)*1.6f))));}
  float f=1-expf(-powf(t*.0085f,1.4f));V hz=mixv(v(.95f,.45f,.26f),v(1.4f,.75f,.32f),powf(mx(dot(d,SUN),0),6));return mixv(c,hz,f);}
 if(S==3){if(m==2){V r=d;float w1=fbm(v(p.x*.55f,1,p.z*.9f),4)-.47f,w2=fbm(v(p.x*.5f+9,3,p.z*.8f),4)-.47f;V nn=nrm(v(w1*.10f,1,w2*.10f));r=nrm(sub(d,mul(nn,2*dot(d,nn))));r.y=fabsf(r.y);V c=dep<1?shade(add(p,v(0,.03f,0)),r,dep+1):sky(r);float fz=.25f+.75f*powf(1-mx(-dot(d,nn),0),3);c=add(mul(v(.05f,.13f,.16f),1-fz),mul(c,fz));float f=1-expf(-powf(t*.0042f,1.5f));return mixv(c,mixv(v(.86f,.66f,.52f),v(1.3f,.9f,.52f),powf(mx(dot(d,SUN),0),5)),f);}
  if(m==1){float sl=n.y;V gr=mixv(v(.16f,.23f,.05f),v(.30f,.31f,.07f),fbm(v(p.x*.4f,0,p.z*.4f),4));gr=mul(gr,.65f+.7f*fine);if(t<30){float fl=h3(p.x*7,0,p.z*7);if(fl>.985f)gr=v(.9f,.75f,.25f);else if(fl<.010f)gr=v(.85f,.35f,.45f);}al=mixv(mul(v(.34f,.29f,.25f),.6f+.7f*g),gr,ss(.70f,.84f,sl));if(p.y<-.7f)al=mixv(v(.45f,.36f,.24f),al,ss(-1.2f,-.7f,p.y));}
  else if(m==3){float br=(fr(p.y*1.3f)<.08f||fr((p.x+p.z)*.8f+floorf(p.y*1.3f)*.5f)<.06f)?.75f:1;al=mul(v(.62f,.56f,.48f),(.75f+.4f*g)*br);float wx=fr((p.x+p.z)*.45f)-.5f,wy=fr(p.y*.33f)-.5f;if(fabsf(wx)<.10f&&fabsf(wy)<.17f&&p.y>11.5f&&fabsf(n.y)<.3f){al=v(.05f,.04f,.04f);if(h3((p.x+p.z)*.45f,p.y*.33f,4)>.45f)em=v(2.4f,1.35f,.45f);}}
  else if(m==4)al=mul(v(.16f,.25f,.36f),.75f+.5f*g);else if(m==5)al=mul(v(.06f,.13f,.05f),.6f+.9f*fine);else al=v(.2f,.13f,.08f);
  float nl=mx(dot(n,SUN),0),sh=nl>0?shadow(add(p,mul(n,.05f)),SUN,90,10):0;float a=ao(p,n);V c=had(al,add(mul(v(3.3f,2.25f,1.25f),nl*sh),mul(v(.50f,.55f,.72f),(.6f+.4f*n.y)*a)));c=add(c,em);float f=1-expf(-powf(t*.0045f,1.5f));return mixv(c,mixv(v(.86f,.66f,.52f),v(1.3f,.9f,.52f),powf(mx(dot(d,SUN),0),5)),f);}
 { // neon
  float side=p.x>0?1:-1,id=floorf(p.z/8);switch(m){case 1:al=mul(v(.035f,.036f,.042f),.7f+.7f*g);ref=.20f+.65f*ss(.44f,.60f,fbm(v(p.x*.55f,0,p.z*.33f),5));if(fabsf(p.x)<.06f&&fr(p.z/4)<.5f)al=v(.35f,.33f,.28f);break;case 2:al=mul(mixv(v(.12f,.11f,.13f),v(.17f,.12f,.10f),h3(id,side,40)),.7f+.6f*g);break;
  case 3:{float wy=floorf(p.y/2.6f),wz=floorf((fr(p.z/8)*8-4)/1.9f+.5f);float a=h3(id*7+wz,wy,side+50);al=v(.02f,.025f,.03f);ref=.2f;if(a>.55f){V cc=a>.85f?v(.35f,.6f,1):v(1,.62f,.28f);em=mul(cc,.5f*(.6f+.6f*n3(v(p.x*2,p.y*3,p.z*3))));}break;}
  case 4:al=mul(v(.10f,.10f,.11f),.7f+.6f*g);ref=.15f;break;case 5:al=v(.05f,.05f,.055f);ref=.05f;break;case 6:al=v(.05f,.06f,.09f);ref=.35f;break;case 7:al=v(.01f,.01f,.012f);ref=.5f;break;case 8:em=v(4,.2f,.12f);break;case 9:al=v(.05f,.045f,.05f);break;
  case 20:case 21:{V c=neon(id,side,m-20);float gl=fabsf(n.z)>.5f?glyph((fabsf(p.x)-4),p.y*.8f,id+m):1;em=add(mul(c,2.6f*gl),mul(c,.32f));if(gl>.5f)em=add(em,v(.5f,.5f,.5f));break;}
  case 22:{V c=h3(id,side,60)>.5f?v(1,.62f,.30f):v(.45f,.75f,1);float fz=fr(p.z*.9f);em=mul(c,h3(id,side,61)>.3f?(fz<.05f?.05f:.85f*(.5f+.8f*n3(v(1,p.y*3,p.z*4)))):.04f);al=v(.03f,.03f,.03f);break;}}
  V c=mul(al,.10f*(.6f+.4f*n.y));c=had(c,v(1,.9f,1.4f));
  for(int i=-1;i<=1;i++)for(int s=-1;s<=1;s+=2){float ii=id+i;for(int k=0;k<3;k++){V lc,lp;float dp=.9f*h3(ii,s,1);if(k<2){if(h3(ii,s,11+k)<=.25f)continue;lc=mul(neon(ii,s,k),3.4f);lp=v(s*(4.5f+dp),3.4f+k*3.1f+1.2f*h3(ii,s,13+k),ii*8+4+2.2f-4.2f*h3(ii,s,19+k));}else{if(h3(ii,s,61)<=.3f)continue;lc=mul(h3(ii,s,60)>.5f?v(1,.62f,.30f):v(.45f,.75f,1),2.6f);lp=v(s*(4.9f+dp),1.5f,ii*8+4);}V q=sub(lp,p);float ds=len(q);V ld=mul(q,1/ds);float nl=mx(dot(n,ld),0)*.85f+.15f;c=add(c,mul(had(al,lc),nl/(.6f+ds*ds*.28f)*1.9f));}}
  c=mul(c,.3f+.7f*ao(p,n));c=add(c,em);if(ref>.02f&&dep<1){float k=m==1?.05f:.0f;V nn=nrm(add(n,v((n3(v(p.x*5,1,p.z*2.2f))-.5f)*k,0,(n3(v(p.x*5+7,1,p.z*2.2f))-.5f)*k*2.2f)));V r=nrm(sub(d,mul(nn,2*dot(d,nn))));float fz=ref*(.30f+.70f*powf(1-mx(-dot(d,nn),0),3));c=add(c,mul(shade(add(p,mul(n,.015f)),r,dep+1),fz));}
  V fog=mixv(v(.16f,.07f,.20f),v(.07f,.10f,.20f),.5f+.5f*sinf(p.z*.08f));return mixv(c,fog,1-expf(-powf(t*.017f,1.3f)));}
}
static float tone(float x){x*=1;x=(x*(2.51f*x+.03f))/(x*(2.43f*x+.59f)+.14f);x=cl(x,0,1);return powf(x,1/2.2f);}
int main(int c,char**a){S=atoi(a[1]);int W=atoi(a[2]),H=atoi(a[3]),A=atoi(a[4]);unsigned char*o=malloc(W*H*3);
 V ro[5]={{-.35f,1.62f,.2f},{.4f,1.7f,-.2f},{0,2.1f,2.2f},{-1,5.2f,-7},{-.7f,1.65f,.5f}},ta[5]={{.12f,1.45f,10},{-.1f,2.0f,10},{0,1.6f,12},{9.5f,8.6f,44},{.35f,3.1f,14}};float fov[5]={1.15f,1.0f,1.15f,1.55f,1.05f},ex[5]={2.3f,.47f,.50f,.50f,.42f};
 ro[2].x=road(2.2f)+.2f;ta[2].x=road(14)+.9f;if(S==3)for(int i=0;i<400&&TN<46;i++){float a=h3(i,3,1),b=h3(i,5,2);V c=i<240?v(16+34*(a-.5f)*2,0,70+26*(b-.75f)*2):v(-20+16*a,0,2+14*b);float hh=land(c.x,c.z);if(hh<-.6f||(fabsf(c.x-16)<11.5f&&fabsf(c.z-70)<9.5f)||(fabsf(c.x-16)<5&&c.z<70))continue;TP[TN]=v(c.x,hh,c.z);TS[TN++]=.62f+.5f*h3(i,7,3);}
 SUN=S==1?nrm(v(.52f,.80f,-.42f)):S==2?nrm(v(.10f,.115f,1)):nrm(v(-.52f,.24f,.82f));V f=nrm(sub(ta[S],ro[S])),r=nrm(cross(v(0,1,0),f)),u=cross(f,r);
#pragma omp parallel for schedule(dynamic,2)
 for(int y=0;y<H;y++)for(int x=0;x<W;x++){V s=v(0,0,0);for(int i=0;i<A*A;i++){float px=(x+(i%A+.5f)/A-W*.5f)/H*2,py=-(y+(i/A+.5f)/A-H*.5f)/H*2;V d=nrm(add(mul(f,fov[S]*1.5f),add(mul(r,px),mul(u,py))));V q=mul(shade(ro[S],d,0),ex[S]);s=add(s,v(tone(q.x),tone(q.y),tone(q.z)));}s=mul(s,1.f/(A*A));float vx=(x-W*.5f)/W,vy=(y-H*.5f)/H,vg=1-.55f*(vx*vx+vy*vy);unsigned char*p=o+(y*W+x)*3;p[0]=(int)(cl(s.x*vg,0,1)*255+.5f);p[1]=(int)(cl(s.y*vg,0,1)*255+.5f);p[2]=(int)(cl(s.z*vg,0,1)*255+.5f);}
 printf("P6\n%d %d\n255\n",W,H);fwrite(o,1,W*H*3,stdout);}
