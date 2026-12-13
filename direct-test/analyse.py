"""Offline only. Summarize the two session streams without treating shared replies as ACKs."""
import json,sys,zipfile,statistics,math
from collections import Counter,defaultdict
from datetime import datetime

def read(z,path):
    rows=[]
    for line in z.read(path).splitlines():
        try:rows.append(json.loads(line))
        except (json.JSONDecodeError,UnicodeError):print('WARNING incomplete trace row in',path)
    if not rows or rows[-1].get('event',rows[-1].get('evt'))!='stop':
        print('WARNING trace ended at cap or session stopped abruptly:',path)
    return rows

def report(label,x):
    if not x:print(label,'no usable pairs');return
    x=sorted(x)
    print(f'{label}: n={len(x)}, median {statistics.median(x):.2f}, p95 {x[math.ceil(.95*len(x))-1]:.2f}, max {max(x):.2f} ms')

def utc(r):return datetime.fromisoformat(r['utc'].replace('Z','+00:00')).timestamp()*1000
def norm(s):return ''.join(str(s).lower().split()).replace(',','.').replace('−','-')
def run(archive):
    with zipfile.ZipFile(archive) as z:
        p=read(z,'plugin.jsonl');h=read(z,'engine.jsonl')
    if not p or not h:raise ValueError('missing trace')
    if len(p)<2 or h[0]['data']['pid']!=p[1].get('pid') or abs(utc(h[0])-utc(p[0]))>10000:
        raise ValueError('Unpaired sessions. Do not combine different profile launches.')
    hz=h[0]['data']['frequency']
    groups=defaultdict(list)
    for r in p:groups[r['event']].append(r)
    print('Encoder events',len(groups['encoder_event']),'signed ticks',sum(r['ticks'] for r in groups['encoder_event']))
    print('Plugin events',dict(Counter(r['event'] for r in p)))
    print('Engine events',dict(Counter(r['evt'] for r in h)))
    print('Motion modes',dict(Counter(r['mode'] for r in groups['motion'])))
    print('Dropped lines',groups['stop'][-1].get('dropped') if groups['stop'] else '?',h[-1]['data']['dropped'] if h[-1]['evt']=='stop' else '?')
    report('Queue',[r['queueWaitMs'] for r in groups['worker_start'] if r['op']=='turn' and r['queueWaitMs'] is not None])
    report('UIA turn validation',[r['validationMs'] for r in groups['worker_reply'] if r['op']=='turn' and r.get('validationMs') is not None])
    report('First eligible event to engine dispatch',[r['sentMs']-r['firstEventMs'] for r in groups['pipe_send'] if r.get('firstEventMs') is not None])
    report('Engine reply (send result only)',[r['elapsedMs'] for r in groups['pipe_reply']])
    report('WinRT send call',[(r['data']['end']-r['data']['start'])*1000/hz for r in h if r['evt']=='tx'])
    report('Dispatch to candidate input including IPC',[r['elapsedMs'] for r in groups['candidate_response']])
    tx={r['data']['id']:r for r in h if r['evt']=='tx'}
    rx={r['data']['index']:r for r in h if r['evt']=='rx'}
    report('Receive callback through decode and log enqueue',[(r['qpc']-r['data']['arrival'])*1000/hz for r in rx.values() if 'arrival' in r['data']])
    report('Last transmit to candidate input (native clock)',[(rx[r['index']]['data'].get('arrival',rx[r['index']]['qpc'])-tx[r['id']]['data']['start'])*1000/hz for r in groups['candidate_response'] if r['index'] in rx and r['id'] in tx and rx[r['index']]['qpc']>=tx[r['id']]['data']['start']])
    changes=defaultdict(list)
    for r in groups['edit_value']:changes[(r['block'],r['address'])].append(r)
    for k,rs in changes.items():
        if None in k:continue
        name=rs[0]['name']
        candidates=[r for r in groups['candidate_response'] if r['k']=='%d/%d'%k and r['inRange']]
        if not candidates:continue
        polls=[r['qpc'] for r in rx.values() if (f:=r['data']['frame']) and f['action']==13 and (f['block'],f['address'])==k]
        print('\n',name,k,'same-action candidates',len(candidates),'display reads',len(polls))
        report('Observed display response interval',[(b-a)*1000/hz for a,b in zip(polls,polls[1:])])
        # Only compare isolated changes. A subsequent detent, reset or navigation
        # closes the window so a different preset cannot appear to confirm one.
        windows=[];render=[];unmatched=0
        barriers=sorted([r['ms'] for r in p if r['event'] in ('cache_reset','encoder_event')])
        for c in candidates:
            start=c['ms'];end=next((b for b in barriers if b>start),float('inf'))
            if end-start<350:continue
            end=min(end,start+3000)
            match=next((r for r in rs if start<=r['ms']<end and norm(r['value'])==norm(c['text']) and 'old' in r),None)
            if not match:unmatched+=1;continue
            windows.append(match['ms']-start)
            shown=next((r for r in groups['display_send'] if match['ms']<=r['ms']<end and r.get('index')==match['index'] and r.get('name')==match['name'] and norm(r.get('value'))==norm(match['value'])),None)
            if shown:render.append(shown['ms']-match['ms'])
        report('Isolated response to matching Edit caption',windows)
        report('Observed Edit change to Deck send',render)
        print('Unmatched isolated replies',unmatched)
    print('Matches use timing and formatted text. There is no transaction ID or screen capture. Missing or coalesced UIA updates, units and overlapping clients can prevent a match.')
if __name__=='__main__':run(sys.argv[1])
