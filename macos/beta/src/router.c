/* AM4 Control Mac Beta 0.1.0: MIDI 1.0 pass-through diagnostic only.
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

#define TO_NAME "AM4 Beta To Hardware"
#define FROM_NAME "AM4 Beta From Hardware"
static MIDIClientRef client;
static MIDIPortRef inPort, outPort;
static MIDIEndpointRef hwIn, hwOut, virtualIn, virtualOut;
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
    size_t count=0; MIDIEndpointRef only=0;
    for (ItemCount i=0;i<n;i++) {
        MIDIEndpointRef e=input?MIDIGetSource(i):MIDIGetDestination(i);
        if(!candidate(e)) continue;
        char name[512]; endpointName(e,name,sizeof(name));
        printf("  %lu: %s\n",(unsigned long)i+1,name); count++; only=e;
    }
    if (!count) {fprintf(stderr,"No eligible physical AM4 %s found. Check USB and Audio MIDI Setup.\n",input?"input":"output");return 0;}
    char answer[80]; printf(count==1?"Press Return to select the only candidate, or enter its number: ":"Enter the correct AM4 port number: ");fflush(stdout);
    if(!fgets(answer,sizeof(answer),stdin))return 0;
    if(answer[0]=='\n' && count==1)return only;
    char *end;errno=0; unsigned long i=strtoul(answer,&end,10);
    if(errno || end==answer || (*end!='\n' && *end!='\0') || !i || i>n) return 0;
    MIDIEndpointRef e=input?MIDIGetSource(i-1):MIDIGetDestination(i-1);
    return candidate(e)?e:0;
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
    int result=fprintf(f,"{\"version\":\"0.1.0\",\"state\":\"%s\",\"time\":%lld,\"pid\":%ld,\"editorLists\":%llu,\"hardwareLists\":%llu,\"editorBytes\":%llu,\"hardwareBytes\":%llu,\"sendError\":%d}\n",state,(long long)time(NULL),(long)getpid(),(unsigned long long)atomic_load(&editorLists),(unsigned long long)atomic_load(&hardwareLists),(unsigned long long)atomic_load(&editorBytes),(unsigned long long)atomic_load(&hardwareBytes),atomic_load(&sendError));
    int closeResult=fclose(f);
    if(result<0 || closeResult!=0 || rename(temp,final)!=0){perror("write status");unlink(temp);}
}
static void receive(const MIDIPacketList *packets, void *ref, void *source) {
    (void)source;
    bool hardware=(uintptr_t)ref==1;
    if(!atomic_load(&active) || atomic_load(&sendError))return;
    /* Preserve CoreMIDI packet boundaries and original timestamps, including
       segmented SysEx. No parsing, rewriting, injection, queue or replay. */
    OSStatus err=hardware?MIDIReceived(virtualOut,packets):MIDISend(outPort,hwOut,packets);
    if(err!=noErr){atomic_store(&sendError,(int)err);atomic_store(&active,false);return;}
    uint64_t bytes=0; const MIDIPacket *p=&packets->packet[0];
    for(UInt32 i=0;i<packets->numPackets;i++){bytes+=p->length;p=MIDIPacketNext(p);}
    atomic_fetch_add(hardware?&hardwareLists:&editorLists,1);
    atomic_fetch_add(hardware?&hardwareBytes:&editorBytes,bytes);
}
static bool check(OSStatus s,const char *what){if(s==noErr)return true;fprintf(stderr,"%s failed: OSStatus %d\n",what,(int)s);return false;}
int main(int argc,char **argv){
    if(argc!=2){fprintf(stderr,"Run with the kit's Run-Router.sh script.\n");return 2;}
    stateDir=argv[1];umask(077);setvbuf(stdout,NULL,_IOLBF,0);
    char lockpath[PATH_MAX];if(snprintf(lockpath,sizeof(lockpath),"%s/router.lock",stateDir)>=(int)sizeof(lockpath))return 2;
    int lock=open(lockpath,O_RDWR|O_CREAT|O_NOFOLLOW,0600);
    if(lock<0 || flock(lock,LOCK_EX|LOCK_NB)!=0){fprintf(stderr,"A router is running or lock unavailable. Do not start a second instance.\n");if(lock>=0)close(lock);return 2;}
    struct sigaction sa={0};sa.sa_handler=onSignal;sigemptyset(&sa.sa_mask);sigaction(SIGINT,&sa,NULL);sigaction(SIGTERM,&sa,NULL);
    int result=1;
    status("starting");printf("AM4 Control Mac Beta 0.1.0 — pass-through only\nClose AM4-Edit before selecting ports. No MIDI will be generated by this tool.\n");
    if(!check(MIDIClientCreate(CFSTR("AM4 Beta Router"),NULL,NULL,&client),"MIDIClientCreate"))goto done;
    hwIn=selectPort(true);if(!hwIn || stopping)goto done;
    hwOut=selectPort(false);if(!hwOut || stopping)goto done;
    if(!deviceOf(hwIn)||deviceOf(hwIn)!=deviceOf(hwOut)){fprintf(stderr,"Selected input/output do not belong to the same CoreMIDI device. Aborted.\n");goto done;}
    if(nameExists(TO_NAME,false)||nameExists(FROM_NAME,true)){fprintf(stderr,"Beta endpoint name already exists. Stop the other router or remove conflicting test endpoints manually.\n");goto done;}
    if(!check(MIDIOutputPortCreate(client,CFSTR("AM4 Beta Physical Out"),&outPort),"Output port"))goto done;
    if(!check(MIDIInputPortCreate(client,CFSTR("AM4 Beta Physical In"),receive,(void*)(uintptr_t)1,&inPort),"Input port"))goto done;
    if(!check(MIDISourceCreate(client,CFSTR(FROM_NAME),&virtualOut),"Virtual source"))goto done;
    if(!check(MIDIDestinationCreate(client,CFSTR(TO_NAME),receive,(void*)(uintptr_t)0,&virtualIn),"Virtual destination"))goto done;
    if(!check(MIDIPortConnectSource(inPort,hwIn,NULL),"Connect hardware source"))goto done;
    if(!present(hwIn,true)||!present(hwOut,false))goto done;
    atomic_store(&active,true);status("connected");
    printf("CONNECTED. Open AM4-Edit and set MIDI Input = %s; MIDI Output = %s.\n",FROM_NAME,TO_NAME);
    printf("Counters are successfully forwarded CoreMIDI packet lists and bytes, NOT individual SysEx messages.\nPress Control-C to stop. If hardware is removed, the test stops; restart manually.\n");
    unsigned ticks=0;
    while(!stopping && !atomic_load(&sendError)){
        CFRunLoopRunInMode(kCFRunLoopDefaultMode,0.5,false);usleep(500000);
        if(!present(hwIn,true)||!present(hwOut,false)){fprintf(stderr,"Physical AM4 port removed/offline; stopping route.\n");goto done;}
        status("connected");
        if(++ticks%10==0)printf("EDIT>HW lists=%llu bytes=%llu | HW>EDIT lists=%llu bytes=%llu\n",(unsigned long long)atomic_load(&editorLists),(unsigned long long)atomic_load(&editorBytes),(unsigned long long)atomic_load(&hardwareLists),(unsigned long long)atomic_load(&hardwareBytes));
    }
    result=atomic_load(&sendError)?1:0;
    if(atomic_load(&sendError))fprintf(stderr,"CoreMIDI send failed: %d\n",atomic_load(&sendError));
done:
    atomic_store(&active,false);
    if(inPort && hwIn) MIDIPortDisconnectSource(inPort,hwIn);
    if(virtualIn) MIDIEndpointDispose(virtualIn);
    if(inPort) MIDIPortDispose(inPort);
    if(outPort) MIDIPortDispose(outPort);
    if(virtualOut) MIDIEndpointDispose(virtualOut);
    if(client) MIDIClientDispose(client);
    status(result?"failed":"stopped");
    printf("STOPPED. Restore physical AM4 MIDI input/output in Edit when finished.\n");
    flock(lock,LOCK_UN);close(lock);return result;
}
