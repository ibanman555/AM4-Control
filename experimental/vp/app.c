#ifdef WINBUILD
#define select ignore_unix_select
#endif
#include <stdio.h>
#include <string.h>
#include <stdlib.h>
#include <stdint.h>
#include "ui.h"
typedef unsigned char B;
#ifdef WINBUILD
#undef select
typedef uintptr_t Socket;
typedef struct {unsigned n;Socket slots[64];} Set;
struct endpoint {unsigned short family,port;unsigned ip;char pad[8];};
extern int WSAStartup(unsigned short,void*),closesocket(Socket),bind(Socket,void*,int),listen(Socket,int),recv(Socket,void*,int,int),send(Socket,const void*,int,int),select(int,Set*,void*,void*,void*),setsockopt(Socket,int,int,const void*,int);
extern Socket socket(int,int,int),accept(Socket,void*,void*);extern unsigned short htons(unsigned short);extern unsigned htonl(unsigned);
extern intptr_t ShellExecuteA(void*,const char*,const char*,const char*,const char*,int);extern void ExitProcess(unsigned),Sleep(unsigned);
#define ADD(s,f) ((f)->slots[(f)->n++]=(s))
static int ready(Socket s,Set*f){for(unsigned i=0;i<f->n;i++)if(f->slots[i]==s)return 1;return 0;}
static void timeout(Socket s){int v=1800;setsockopt(s,65535,0x1006,&v,4);setsockopt(s,65535,0x1005,&v,4);}
#else
#include <arpa/inet.h>
#include <sys/socket.h>
#include <sys/select.h>
#include <signal.h>
#include <unistd.h>
typedef int Socket;
typedef fd_set Set;
#define ADD FD_SET
#define ready FD_ISSET
#define closesocket close
static void timeout(Socket s){struct timeval t={2,0};setsockopt(s,SOL_SOCKET,SO_RCVTIMEO,&t,sizeof t);setsockopt(s,SOL_SOCKET,SO_SNDTIMEO,&t,sizeof t);}
#endif
#define BAD ((Socket)-1)
static Socket host=BAD;
static Socket listener(int port){
 Socket s=socket(2,1,6);if(s==BAD)return BAD;
#ifdef WINBUILD
 struct endpoint a={2,htons(port),htonl(0x7f000001),{0}};int ex=1;setsockopt(s,65535,-5,&ex,4);
#else
 struct sockaddr_in a={0};a.sin_family=AF_INET;a.sin_port=htons(port);a.sin_addr.s_addr=htonl(0x7f000001);int ex=1;setsockopt(s,SOL_SOCKET,SO_REUSEADDR,&ex,4);
#endif
 if(bind(s,(void*)&a,sizeof a)||listen(s,16)){closesocket(s);return BAD;}return s;
}
static int io(Socket s,void *data,int n,int write){B*p=data;while(n>0){int k=write?send(s,p,n,0):recv(s,p,n,0);if(k<=0)return 0;n-=k;p+=k;}return 1;}
static unsigned le(B*p){return p[0]|(unsigned)p[1]<<8;}
static unsigned be(B*p){return (unsigned)p[0]<<24|(unsigned)p[1]<<16|(unsigned)p[2]<<8|p[3];}
static void big(B*p,unsigned n){p[0]=n>>24;p[1]=n>>16;p[2]=n>>8;p[3]=n;}
static void word(B*p,unsigned n){p[0]=n;p[1]=n>>8;}
#define FT(id) 133,id,9,1,149,31,177,2
static B report[]={6,0,255,9,1,161,1,21,0,38,255,0,117,8,133,1,9,1,150,255,1,129,2,133,2,9,1,150,255,3,145,2,FT(3),FT(4),FT(5),FT(6),FT(7),FT(8),FT(10),192};
static B device[]={18,1,0,2,0,0,0,64,217,15,132,0,0,1,1,2,3,1};
static B config[]={9,2,41,0,1,1,0,128,250,9,4,0,0,2,3,0,0,0,9,33,17,1,0,1,34,sizeof report,0,7,5,129,3,0,2,1,7,5,2,3,0,4,1};
static const char sn[]="VPAM40000001";
static int desc(int kind,int idx,B*out){B*p;int n;switch(kind){
case 1:p=device;n=18;break;case 2:p=config;n=41;break;case 33:p=config+18;n=9;break;case 34:p=report;n=sizeof report;break;
case 3:{const char*str[]={"","Elgato","Stream Deck +",sn};if(idx>3)return -1;if(!idx){memcpy(out,"\004\003\011\004",4);return 4;}n=2+2*strlen(str[idx]);out[0]=n;out[1]=3;for(int j=2;j<n;j+=2)word(out+j,str[idx][(j-2)/2]);return n;}default:return -1;}memcpy(out,p,n);return n;}
typedef struct{B *buf,*image;int size,cap,next,length,x,y,w,h;unsigned version;} Frame;
static Frame frames[42];static unsigned generation,sleepTime;
static void display(B*b,int len){if(len<8||b[0]!=2)return;int id=b[2],last=b[3],page=le(b+6),size=le(b+4),hdr=8,x=0,y=0,w=0,h=0;
 switch(b[1]){case 7:if(id>=8)return;break;case 8:id=9;break;case 11:id=8;break;case 12:if(len<16)return;x=le(b+2);y=le(b+4);w=le(b+6);h=le(b+8);if(!w||!h||x+w>800||y+h>100)return;for(id=10;id<42;id++){Frame*f=frames+id;if(!f->w||(f->x==x&&f->y==y&&f->w==w&&f->h==h))break;}if(id==42)return;last=b[10];page=le(b+11);size=le(b+13);hdr=16;break;default:return;}
 Frame*f=frames+id;if(!page){f->size=f->next=0;f->x=x;f->y=y;f->w=w;f->h=h;}
 if(page!=f->next||size<=0||size>len-hdr||size+f->size>1048576)return;
 if(size+f->size>f->cap){int cap=(size+f->size)*2;B*p=realloc(f->buf,cap);if(!p)return;f->cap=cap;f->buf=p;}
 memcpy(f->buf+f->size,b+hdr,size);f->size+=size;f->next++;
 if(last&&f->size>=2&&f->buf[0]==255&&f->buf[1]==216){free(f->image);f->image=f->buf;f->length=f->size;f->buf=NULL;f->cap=f->size=0;f->version=++generation;}
}
static unsigned reportedVersions;
static int paused;
static int unsupportedWrite(int reportId,int command){
 char line[160];
 sprintf(line,"Virtual Plus paused: unsupported USB write, report 0x%02X command 0x%02X.",reportId,command);
 puts(line);
 paused=1;
 return -1;
}
static int outputReport(B *bytes,int size){
 if(size<2)return -1;
 if(bytes[0]!=2)return unsupportedWrite(bytes[0],bytes[1]);
 switch(bytes[1]){
 case 7:case 8:case 11:case 12:display(bytes,size);return 0;
 default:return unsupportedWrite(bytes[0],bytes[1]);
 }
}
static int control(B*s,B*b,int n,B*out){int type=s[0],r=s[1],val=le(s+2);
 if(r==6&&(type&128)&&!(type&96))return desc(val>>8,val&255,out);
 if(type==161&&r==1){int id=val&255;out[0]=id;switch(id){case 4:case 5:case 7:out[1]=12;memcpy(out+6,"2.0.3.2",7);
 if(!(reportedVersions&(1u<<id))){char line[100];sprintf(line,"Firmware read 0x%02X -> 2.0.3.2 (simulated)",id);puts(line);reportedVersions|=1u<<id;}break;case 6:out[1]=12;memcpy(out+2,sn,12);break;case 8:out[1]=2;out[2]=4;word(out+3,120);word(out+5,120);word(out+7,800);word(out+9,480);out[11]=24;break;case 10:out[1]=4;memcpy(out+2,&sleepTime,4);break;default:return -1;}return 32;}
 if(type==33&&r==9){
  if(n<2)return -1;
  if(val==0x202)return outputReport(b,n);
  if(val!=0x303||b[0]!=3)return unsupportedWrite(b[0],b[1]);
  switch(b[1]){
  case 2:case 5:case 6:case 8:return 0;
  case 13:if(n<6)return -1;memcpy(&sleepTime,b+2,4);return 0;
  default:return unsupportedWrite(b[0],b[1]);
  }
 }
 if(type==33&&(r==10||r==11))return 0;
 if(!(type&96)){switch(r){case 0:return 2;case 8:out[0]=1;return 1;case 10:return 1;case 1:case 3:case 5:case 9:case 11:return 0;}}return -1;
}
static B keys[8],dials[4],events[128][18];static int queued,pending;
static unsigned acceptedCount,readCount,sentCount;
typedef struct{unsigned seq,n;} Read;static Read reads[64];
static void drop(void){if(host!=BAD)closesocket(host);host=BAD;queued=pending=0;memset(keys,0,8);memset(dials,0,4);for(int i=0;i<42;i++){free(frames[i].buf);free(frames[i].image);}memset(frames,0,sizeof frames);}
static int ret(unsigned cmd,unsigned seq,int status,int actual,B*data,int n){B h[48]={0};big(h,cmd);big(h+4,seq);big(h+20,status);if(cmd==3)big(h+24,actual);return io(host,h,48,1)&&io(host,data,n,1);}
static void pump(void){
 while(host!=BAD && queued && pending){
  B reportBytes[512]={0};
  memcpy(reportBytes,events[0],4+events[0][2]);
  unsigned length=reads[0].n;
  if(length>sizeof reportBytes)length=sizeof reportBytes;
  if(!ret(3,reads[0].seq,0,length,reportBytes,length)){drop();return;}
  sentCount++;
  memmove(events,events+1,--queued*sizeof events[0]);
  memmove(reads,reads+1,--pending*sizeof reads[0]);
 }
}
static int action(char*path){
 if(strncmp(path,"/input/",7)||host==BAD||queued>=128)return 0;
 char *name=path+7, *args=name;
 while(*args && *args!='/')args++;
 if(!*args)return 0;
 *args++=0;
 int i,v,t,x,y;
 int n=sscanf(args,"%d/%d/%d/%d/%d",&i,&v,&t,&x,&y);
 if(n<2)return 0;
 B*e=events[queued];memset(e,0,18);e[0]=1;
 if(!strcmp(name,"key")&&(unsigned)i<8&&(unsigned)v<=1){keys[i]=v;e[2]=8;memcpy(e+4,keys,8);}
 else if(!strcmp(name,"push")&&(unsigned)i<4&&(unsigned)v<=1){dials[i]=v;e[1]=3;e[2]=5;memcpy(e+5,dials,4);}
 else if(!strcmp(name,"turn")&&(unsigned)i<4&&(v>=-127&&v<=127&&v!=0)){e[1]=3;e[2]=5;e[4]=1;e[5+i]=v;}
 else if(!strcmp(name,"touch")&&n==5&&t>=1&&t<=3&&(unsigned)i<800&&(unsigned)v<100&&(unsigned)x<800&&(unsigned)y<100){e[1]=2;e[2]=t==3?14:10;e[4]=t;word(e+6,i);word(e+8,v);word(e+10,x);word(e+12,y);}
 else return 0;acceptedCount++;queued++;pump();return 1;
}
static B transfer[1048576];
static int urb(void){B h[48],out[1024]={0};if(!io(host,h,48,0))return 0;unsigned cmd=be(h),seq=be(h+4),dir=be(h+12),ep=be(h+16),n=be(h+24);
 if(cmd==2){int j=0;while(j<pending&&reads[j].seq!=be(h+20))j++;int found=j<pending;if(found){memmove(reads+j,reads+j+1,(pending-j-1)*sizeof(Read));pending--;}return ret(4,seq,found?-104:0,0,NULL,0);}
 if(cmd!=1||dir>1||n>sizeof transfer||(!dir&&!io(host,transfer,n,0)))return 0;
 if(ep==1&&dir){if(!n)return ret(3,seq,0,0,NULL,0);readCount++;if(pending==64)return ret(3,seq,-12,0,NULL,0);reads[pending++]=(Read){seq,n};pump();return host!=BAD;}
 int r=-1;if(!ep)r=control(h+40,transfer,dir?0:n,out);else if(ep==2&&!dir){r=0;for(unsigned j=0;j<n;j+=1024){r=outputReport(transfer+j,n-j>1024?1024:n-j);if(r<0)break;}}
 if(paused){ret(3,seq,-32,0,NULL,0);return 0;}
 if(r<0)return ret(3,seq,-32,0,NULL,0);if(!dir)return ret(3,seq,0,n,NULL,0);if((unsigned)r>n)r=n;return ret(3,seq,0,r,out,r);}
static void handshake(Socket s){B h[8],dev[312]={0},bus[32];if(!io(s,h,8,0)||h[0]!=1||h[1]!=17||h[2]!=128)goto done;int op=h[3];if(op!=3&&op!=5)goto done;
 h[2]=0;if(op==3){if(!io(s,bus,32,0))goto done;if(memcmp(bus,"1-1\0",4)||host!=BAD||paused)big(h+4,1);}if(!io(s,h,8,1)||be(h+4))goto done;
 strcpy((char*)dev,"/virtual/AM4-Plus/1-1");memcpy(dev+256,"1-1",3);big(dev+288,1);big(dev+292,1);big(dev+296,3);dev[300]=15;dev[301]=217;dev[303]=132;dev[304]=1;dev[309]=dev[310]=dev[311]=1;
 if(op==5){B one[]={0,0,0,1},iface[]={3,0,0,0};io(s,one,4,1);io(s,dev,312,1);io(s,iface,4,1);}else if(io(s,dev,312,1)){host=s;reportedVersions=acceptedCount=readCount=sentCount=0;puts("USB/IP client attached.");return;}done:closesocket(s);}
#define LOCAL "127.0.0.1:17423"
typedef struct {Socket s;int used;char data[4096];} Client;
static Client clients[16];
static void reply(Socket s,int status,const char *mime,void *body,int size){
 char head[384];int n=sprintf(head,"HTTP/1.1 %d %s\r\nContent-Type: %s\r\nContent-Length: %d\r\nCache-Control: no-store\r\nX-Frame-Options: DENY\r\nConnection: close\r\n\r\n",status,status==200?"OK":"Error",mime,size);
 if(io(s,head,n,1))io(s,body,size,1);
}
static int header(char *line,const char *name,const char *expected){
 int n=strlen(name);while((line=strstr(line,"\r\n"))!=NULL){line+=2;if(!*line||*line=='\r')break;int i=0;
 for(;i<n&&line[i];i++){int ch=line[i];if(ch>='A'&&ch<='Z')ch+=32;if(ch!=name[i])break;}
 if(i==n&&line[i]==':'){char *p=line+i+1;while(*p==' '||*p=='\t')p++;int len=strlen(expected);return !strncmp(p,expected,len)&&!strncmp(p+len,"\r\n",2);}
 }return 0;
}
static void http(Client *c){char method[8],path[256],body[4096];int status=404,len=0;const char *mime="text/plain";void *data=body;
 if(!header(c->data,"host",LOCAL)||sscanf(c->data,"%7s %255s",method,path)!=2)status=400;
 else if(!strcmp(method,"GET")){
 if(!strcmp(path,"/")){status=200;mime="text/html; charset=utf-8";data=(void*)html;len=strlen(html);}
 else if(!strcmp(path,"/input-status")){status=200;mime="application/json";len=sprintf(body,"{\"accepted\":%u,\"reads\":%u,\"sent\":%u,\"queued\":%d}",acceptedCount,readCount,sentCount,queued);}
 else if(!strcmp(path,"/state")){status=200;mime="application/json";len=sprintf(body,"{\"connected\":%s,\"images\":[",host==BAD?"false":"true");int first=1;for(int i=0;i<42;i++)if(frames[i].version){Frame*f=frames+i;len+=sprintf(body+len,"%s[%d,%u,%d,%d]",first?"":",",i,f->version,f->x,f->y);first=0;}memcpy(body+len,"]}",2);len+=2;}
 else {int id;if(sscanf(path,"/img/%d",&id)==1&&(unsigned)id<42&&frames[id].image){data=frames[id].image;len=frames[id].length;mime="image/jpeg";status=200;}}}
 else if(!strcmp(method,"POST")){status=403;if(header(c->data,"origin","http://" LOCAL)&&header(c->data,"x-virtual-plus","1"))status=action(path)?200:409;}
 reply(c->s,status,mime,data,len);
}
static int run(void){
#ifdef WINBUILD
 static unsigned char wsa[512];if(WSAStartup(514,wsa))return 1;
#else
 signal(SIGPIPE,SIG_IGN);
#endif
 Socket usb=listener(3240),web=listener(17423);
 if(usb==BAD||web==BAD){puts("Cannot open local ports 3240 and 17423. Close any other simulator first.");
#ifdef WINBUILD
 Sleep(6000);
#endif
 return 2;}
 for(int j=0;j<16;j++)clients[j].s=BAD;
 puts("AM4 Virtual Plus Exact Gain  |  http://" LOCAL "/\nKeep this window open. Press Ctrl+C to stop.");
#ifdef WINBUILD
 ShellExecuteA(NULL,"open","http://" LOCAL "/",NULL,NULL,1);
#endif
 for(;;){Set f={0};Socket max=usb>web?usb:web;ADD(usb,&f);ADD(web,&f);if(host!=BAD){ADD(host,&f);if(host>max)max=host;}
 for(int j=0;j<16;j++){Socket s=clients[j].s;if(s!=BAD){ADD(s,&f);if(s>max)max=s;}}
 if(select((int)max+1,&f,NULL,NULL,NULL)<=0)break;
 if(host!=BAD&&ready(host,&f)&&!urb())drop();
 if(ready(usb,&f)){Socket s=accept(usb,NULL,NULL);if(s!=BAD){timeout(s);handshake(s);}}
 for(int j=0;j<16;j++){Client*c=clients+j;if(c->s==BAD||!ready(c->s,&f))continue;
 int n=recv(c->s,c->data+c->used,4095-c->used,0);if(n>0){c->used+=n;c->data[c->used]=0;if(strstr(c->data,"\r\n\r\n"))http(c);else if(c->used<4095)continue;}
 closesocket(c->s);c->s=BAD;}
 if(ready(web,&f)){Socket s=accept(web,NULL,NULL);if(s!=BAD){timeout(s);int j=0;while(j<16&&clients[j].s!=BAD)j++;if(j==16)closesocket(s);else{clients[j].s=s;clients[j].used=0;}}}}
 return 0;
}
#ifdef WINBUILD
void start(void){ExitProcess(run());}
#else
int main(void){return run();}
#endif
