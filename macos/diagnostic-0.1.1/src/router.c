/* AM4 Control Mac Beta 0.1.1: MIDI 1.0 pass-through diagnostic only.
 * No generated MIDI messages, no stored MIDI bytes, no OS-wide changes. */
#include <CoreMIDI/CoreMIDI.h>
#include <CoreFoundation/CoreFoundation.h>
#include <stdatomic.h>
#include <stdbool.h>
#include <stdint.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <signal.h>
#include <time.h>
#include <unistd.h>
#include <fcntl.h>
#include <sys/file.h>
#include <sys/stat.h>
#include <limits.h>
#include <errno.h>
#include <pthread.h>

#define TO_NAME "AM4 Beta To Hardware"
#define FROM_NAME "AM4 Beta From Hardware"
static MIDIClientRef client;
static MIDIPortRef inPort, outPort;
static MIDIEndpointRef hwIn, hwOut, virtualIn, virtualOut;
static pthread_mutex_t routeGate=PTHREAD_MUTEX_INITIALIZER;
static uintptr_t generation=0;
static pthread_cond_t drained=PTHREAD_COND_INITIALIZER;
static unsigned inFlight=0;
static atomic_uint selectedIn,selectedOut;
static atomic_bool removed=false;
static SInt32 inputId, outputId, virtualSourceId, virtualDestId;
static atomic_bool active = false;
static atomic_int sendError = 0;
static atomic_uint_fast64_t editorLists, hardwareLists, editorBytes, hardwareBytes;
static volatile sig_atomic_t stopping;
static const char *stateDir;
static void onSignal(int sig) { (void)sig; stopping = 1; }
static void endpointName(MIDIEndpointRef e, char *s, size_t n) {
    CFStringRef name = NULL;
    if (MIDIObjectGetStringProperty(e, kMIDIPropertyDisplayName, &name) != noErr || !name) {
        if (name) CFRelease(name);
        name = NULL;
        MIDIObjectGetStringProperty(e, kMIDIPropertyName, &name);
    }
    if (!name || !CFStringGetCString(name, s, (CFIndex)n, kCFStringEncodingUTF8)) snprintf(s,n,"(unnamed)");
    if(name) CFRelease(name);
}
static bool online(MIDIEndpointRef e) {
    SInt32 value = 0;
    return e && (MIDIObjectGetIntegerProperty(e, kMIDIPropertyOffline, &value) != noErr || value == 0);
}
static bool present(MIDIEndpointRef e, bool input) {
    ItemCount n = input ? MIDIGetNumberOfSources() : MIDIGetNumberOfDestinations();
    for (ItemCount i=0; i<n; i++) if ((input?MIDIGetSource(i):MIDIGetDestination(i))==e) return online(e);
    return false;
}
static bool candidate(MIDIEndpointRef e) {
    char name[512]; endpointName(e,name,sizeof(name));
    MIDIEntityRef entity=0; MIDIDeviceRef device=0;
    return online(e) && strcasestr(name,"AM4") && !strcasestr(name,"beta") &&
           MIDIEndpointGetEntity(e,&entity)==noErr && entity &&
           MIDIEntityGetDevice(entity,&device)==noErr && device;
}
static MIDIDeviceRef deviceOf(MIDIEndpointRef endpoint) {
    MIDIEntityRef entity=0; MIDIDeviceRef device=0;
    if (MIDIEndpointGetEntity(endpoint,&entity)==noErr && entity) MIDIEntityGetDevice(entity,&device);
    return device;
}
static MIDIEndpointRef selectPort(bool input) {
    ItemCount n=input?MIDIGetNumberOfSources():MIDIGetNumberOfDestinations();
    printf("\nPhysical AM4 %s candidates (device must be connected):\n",input?"source / from hardware":"destination / to hardware");
    if(!n||n>65536)return 0;
    MIDIEndpointRef *choices=calloc((size_t)n,sizeof(*choices));if(!choices)return 0;
    size_t count=0;
    for(ItemCount i=0;i<n;i++) {
        MIDIEndpointRef e=input?MIDIGetSource(i):MIDIGetDestination(i);
        if(!candidate(e)) continue;
        char name[512];endpointName(e,name,sizeof(name));choices[count++]=e;
        printf("  %lu: %s\n",(unsigned long)count,name);
    }
    if(!count){fprintf(stderr,"No eligible physical AM4 %s found. Check USB and Audio MIDI Setup.\n",input?"input":"output");free(choices);return 0;}
    char answer[80];printf(count==1?"Press Return to select the only candidate, or enter its number: ":"Enter the correct AM4 port number: ");fflush(stdout);
    MIDIEndpointRef e=0;
    if(fgets(answer,sizeof(answer),stdin)){
        if(answer[0]=='\n'&&count==1)e=choices[0];
        else{char *end;errno=0;unsigned long i=strtoul(answer,&end,10);if(!errno&&end!=answer&&(*end=='\n'||*end=='\0')&&i&&i<=count)e=choices[i-1];}
    }
    free(choices);return e&&present(e,input)&&candidate(e)?e:0;
}
static bool nameExists(const char *target, bool input) {
    ItemCount n=input?MIDIGetNumberOfSources():MIDIGetNumberOfDestinations();
    for(ItemCount i=0;i<n;i++) {char name[512];endpointName(input?MIDIGetSource(i):MIDIGetDestination(i),name,sizeof(name));if(!strcmp(name,target))return true;}
    return false;
}
static void status(const char *state) {
    char final[PATH_MAX], temp[PATH_MAX];
    if(snprintf(final,sizeof(final),"%s/status.json",stateDir)>=(int)sizeof(final))return;
    if(snprintf(temp,sizeof(temp),"%s/status.%ld.tmp",stateDir,(long)getpid())>=(int)sizeof(temp))return;
    FILE *f=fopen(temp,"w");if(!f){perror("status file");return;}
    int result=fprintf(f,"{\"version\":\"0.1.1\",\"state\":\"%s\",\"time\":%lld,\"pid\":%ld,\"editorLists\":%llu,\"hardwareLists\":%llu,\"editorBytes\":%llu,\"hardwareBytes\":%llu,\"sendError\":%d}\n",state,(long long)time(NULL),(long)getpid(),(unsigned long long)atomic_load(&editorLists),(unsigned long long)atomic_load(&hardwareLists),(unsigned long long)atomic_load(&editorBytes),(unsigned long long)atomic_load(&hardwareBytes),atomic_load(&sendError));
    int closeResult=fclose(f);
    if(result<0 || closeResult!=0 || rename(temp,final)!=0){perror("write status");unlink(temp);}
}
/* Same router owns all physical handles. Never queue or replay offline traffic.
 * Gate protects endpoint identity and sends while changing generations. */
static void receive(const MIDIPacketList *packets, void *ref, void *source) {
    bool hardware=(uintptr_t)ref==1;
    pthread_mutex_lock(&routeGate);
    if(!atomic_load(&active) || atomic_load(&sendError) || atomic_load(&removed) || (hardware && (uintptr_t)source!=generation)){
        pthread_mutex_unlock(&routeGate);return;
    }
    MIDIEndpointRef destination=hardware?virtualOut:hwOut;
    inFlight++;pthread_mutex_unlock(&routeGate);
    // Do not hold the route mutex across Core MIDI calls. Detach drains active
    // callbacks before replacing endpoints; no queued traffic is replayed.
    OSStatus err=hardware?MIDIReceived(destination,packets):MIDISend(outPort,destination,packets);
    pthread_mutex_lock(&routeGate);
    if(err!=noErr){atomic_store(&sendError,(int)err);atomic_store(&active,false);}
    else{
        uint64_t bytes=0; const MIDIPacket *p=&packets->packet[0];
        for(UInt32 i=0;i<packets->numPackets;i++){bytes+=p->length;p=MIDIPacketNext(p);}
        atomic_fetch_add(hardware?&hardwareLists:&editorLists,1);
        atomic_fetch_add(hardware?&hardwareBytes:&editorBytes,bytes);
    }
    if(--inFlight==0)pthread_cond_broadcast(&drained);
    pthread_mutex_unlock(&routeGate);
}
static void notify(const MIDINotification *message,void *ref){
    (void)ref;
    if(message->messageID==kMIDIMsgObjectRemoved && message->messageSize>=sizeof(MIDIObjectAddRemoveNotification)){
        const MIDIObjectAddRemoveNotification *change=(const MIDIObjectAddRemoveNotification*)message;
        if(change->child==atomic_load(&selectedIn)||change->child==atomic_load(&selectedOut))atomic_store(&removed,true);
    }
}
static SInt32 endpointId(MIDIEndpointRef e){SInt32 id=0;if(MIDIObjectGetIntegerProperty(e,kMIDIPropertyUniqueID,&id)!=noErr)return 0;return id;}
static MIDIEndpointRef findPhysical(SInt32 id,bool input){
    if(!id)return 0;
    ItemCount n=input?MIDIGetNumberOfSources():MIDIGetNumberOfDestinations(); MIDIEndpointRef match=0;
    for(ItemCount i=0;i<n;i++){MIDIEndpointRef e=input?MIDIGetSource(i):MIDIGetDestination(i);if(candidate(e)&&endpointId(e)==id){if(match)return 0;match=e;}}
    return match;
}
static bool configPath(char *buf,size_t n){return snprintf(buf,n,"%s/ports.conf",stateDir)<(int)n;}
static bool readConfig(void){
    char path[PATH_MAX];if(!configPath(path,sizeof(path)))return false;
    FILE *f=fopen(path,"r");if(!f)return false;
    long a,b,c,d;char extra;int n=fscanf(f,"%ld %ld %ld %ld %c",&a,&b,&c,&d,&extra);fclose(f);
    if(n!=4||a<INT32_MIN||a>INT32_MAX||b<INT32_MIN||b>INT32_MAX||c<INT32_MIN||c>INT32_MAX||d<INT32_MIN||d>INT32_MAX||!a||!b||!c||!d||a==b||c==d||a==c||a==d||b==c||b==d)return false;
    inputId=(SInt32)a;outputId=(SInt32)b;virtualSourceId=(SInt32)c;virtualDestId=(SInt32)d;return true;
}
static bool saveConfig(void){
    char path[PATH_MAX],temp[PATH_MAX];if(!configPath(path,sizeof(path))||snprintf(temp,sizeof(temp),"%s/ports.%ld.tmp",stateDir,(long)getpid())>=(int)sizeof(temp))return false;
    int fd=open(temp,O_WRONLY|O_CREAT|O_EXCL|O_NOFOLLOW,0600);if(fd<0)return false;
    FILE *f=fdopen(fd,"w");if(!f){close(fd);unlink(temp);return false;}
    int n=fprintf(f,"%ld %ld %ld %ld\n",(long)inputId,(long)outputId,(long)virtualSourceId,(long)virtualDestId);int rc=fclose(f);
    if(n<0||rc||rename(temp,path)){unlink(temp);return false;}return true;
}
static void detach(void){
    pthread_mutex_lock(&routeGate);atomic_store(&active,false);while(inFlight)pthread_cond_wait(&drained,&routeGate);MIDIEndpointRef old=hwIn;hwIn=0;hwOut=0;generation++;atomic_store(&selectedIn,0);atomic_store(&selectedOut,0);pthread_mutex_unlock(&routeGate);
    if(old&&inPort)MIDIPortDisconnectSource(inPort,old);
}
static bool attach(void){
    MIDIEndpointRef a=findPhysical(inputId,true),b=findPhysical(outputId,false);
    if(!a||!b||!deviceOf(a)||deviceOf(a)!=deviceOf(b))return false;
    pthread_mutex_lock(&routeGate);hwIn=a;hwOut=b;uintptr_t token=++generation;atomic_store(&sendError,0);atomic_store(&removed,false);atomic_store(&selectedIn,a);atomic_store(&selectedOut,b);pthread_mutex_unlock(&routeGate);
    if(MIDIPortConnectSource(inPort,a,(void*)token)!=noErr||!present(a,true)||!present(b,false)||atomic_load(&removed)){detach();return false;}
    pthread_mutex_lock(&routeGate);atomic_store(&editorLists,0);atomic_store(&hardwareLists,0);atomic_store(&editorBytes,0);atomic_store(&hardwareBytes,0);atomic_store(&active,true);pthread_mutex_unlock(&routeGate);
    return true;
}
static bool check(OSStatus s,const char *what){if(s==noErr)return true;fprintf(stderr,"%s failed: OSStatus %d\n",what,(int)s);return false;}
int main(int argc,char **argv){
    if(argc<2||argc>3||(argc==3&&strcmp(argv[2],"--saved")&&strcmp(argv[2],"--configure")&&strcmp(argv[2],"--check"))){fprintf(stderr,"Use Run-Router.sh or Router-Service.sh.\n");return 2;}
    bool savedOnly=argc==3&&!strcmp(argv[2],"--saved"),configure=argc==3&&!strcmp(argv[2],"--configure"),validate=argc==3&&!strcmp(argv[2],"--check");
    stateDir=argv[1];umask(077);setvbuf(stdout,NULL,_IOLBF,0);
    char lockpath[PATH_MAX];if(snprintf(lockpath,sizeof(lockpath),"%s/router.lock",stateDir)>=(int)sizeof(lockpath))return 2;
    int lock=open(lockpath,O_RDWR|O_CREAT|O_NOFOLLOW,0600);
    if(lock<0 || flock(lock,LOCK_EX|LOCK_NB)!=0){fprintf(stderr,"A router is running or lock unavailable. Stop it first.\n");if(lock>=0)close(lock);return 2;}
    bool haveConfig=readConfig();
    if(validate){flock(lock,LOCK_UN);close(lock);if(!haveConfig)fprintf(stderr,"No valid saved ports. Run foreground configuration first.\n");return haveConfig?0:2;}
    struct sigaction sa={0};sa.sa_handler=onSignal;sigemptyset(&sa.sa_mask);sigaction(SIGINT,&sa,NULL);sigaction(SIGTERM,&sa,NULL);
    int result=1;
    status("starting");printf("AM4 Control Mac Beta 0.1.1 — pass-through only\n");
    if(savedOnly&&!haveConfig){fprintf(stderr,"No valid saved route; configure in Terminal.\n");goto done;}
    if(!check(MIDIClientCreate(CFSTR("AM4 Beta Router"),notify,NULL,&client),"MIDIClientCreate"))goto done;
    if(!haveConfig||configure){
        MIDIEndpointRef a=selectPort(true),b=0;if(a&&!stopping)b=selectPort(false);
        if(!a||!b||stopping||!deviceOf(a)||deviceOf(a)!=deviceOf(b)){fprintf(stderr,"Invalid or mismatched physical AM4 pair.\n");goto done;}
        inputId=endpointId(a);outputId=endpointId(b);if(!inputId||!outputId||inputId==outputId){fprintf(stderr,"Invalid physical endpoint IDs.\n");goto done;}
    }
    if(nameExists(TO_NAME,false)||nameExists(FROM_NAME,true)){fprintf(stderr,"Beta endpoint name already exists. Stop the other router.\n");goto done;}
    if(!check(MIDIOutputPortCreate(client,CFSTR("AM4 Beta Physical Out"),&outPort),"Output port"))goto done;
    if(!check(MIDIInputPortCreate(client,CFSTR("AM4 Beta Physical In"),receive,(void*)(uintptr_t)1,&inPort),"Input port"))goto done;
    if(!check(MIDISourceCreate(client,CFSTR(FROM_NAME),&virtualOut),"Virtual source"))goto done;
    if(!check(MIDIDestinationCreate(client,CFSTR(TO_NAME),receive,(void*)(uintptr_t)0,&virtualIn),"Virtual destination"))goto done;
    if(haveConfig){
        // Preserve the virtual endpoint IDs across process restarts, if Core MIDI accepts them.
        if(!check(MIDIObjectSetIntegerProperty(virtualOut,kMIDIPropertyUniqueID,virtualSourceId),"Restore virtual source ID")||
           !check(MIDIObjectSetIntegerProperty(virtualIn,kMIDIPropertyUniqueID,virtualDestId),"Restore virtual destination ID"))goto done;
        if(endpointId(virtualOut)!=virtualSourceId||endpointId(virtualIn)!=virtualDestId){fprintf(stderr,"Virtual endpoint ID verification failed.\n");goto done;}
    }else{virtualSourceId=endpointId(virtualOut);virtualDestId=endpointId(virtualIn);}
    if(!virtualSourceId||!virtualDestId||virtualSourceId==virtualDestId||virtualSourceId==inputId||virtualSourceId==outputId||virtualDestId==inputId||virtualDestId==outputId){fprintf(stderr,"Virtual endpoint ID collision.\n");goto done;}
    if((!haveConfig||configure)&&!saveConfig()){fprintf(stderr,"Could not save route.\n");goto done;}
    printf("Virtual ports ready: Edit Input = %s; Edit Output = %s.\n",FROM_NAME,TO_NAME);
    bool waitingPrinted=false;unsigned ticks=0;
    while(!stopping){
        if(hwIn&&(!present(hwIn,true)||!present(hwOut,false)||atomic_load(&sendError)||atomic_load(&removed)||!atomic_load(&active))){
            fprintf(stderr,"Route lost (send error=%d). Dropping old generation; no replay.\n",atomic_load(&sendError));detach();waitingPrinted=false;
        }
        if(!hwIn){
            if(attach()){puts("CONNECTED");waitingPrinted=false;}
            else if(!waitingPrinted){puts("WAIT USB: saved physical AM4 endpoints unavailable; virtual ports remain online.");waitingPrinted=true;}
        }
        status(atomic_load(&active)?"connected":"waiting");
        if(!savedOnly&&++ticks%10==0)printf("EDIT>HW lists=%llu bytes=%llu | HW>EDIT lists=%llu bytes=%llu\n",(unsigned long long)atomic_load(&editorLists),(unsigned long long)atomic_load(&editorBytes),(unsigned long long)atomic_load(&hardwareLists),(unsigned long long)atomic_load(&hardwareBytes));
        CFRunLoopRunInMode(kCFRunLoopDefaultMode,0.5,false);usleep(500000);
    }
    result=0;
done:
    detach();
    if(virtualIn) MIDIEndpointDispose(virtualIn);
    if(inPort) MIDIPortDispose(inPort);
    if(outPort) MIDIPortDispose(outPort);
    if(virtualOut) MIDIEndpointDispose(virtualOut);
    if(client) MIDIClientDispose(client);
    status(result?"failed":"stopped");
    printf("STOPPED. Restore physical AM4 MIDI input/output in Edit if leaving the beta.\n");
    flock(lock,LOCK_UN);close(lock);return result;
}
