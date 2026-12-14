"""Offline only. Summarize the two session streams without treating shared replies as ACKs."""
import json,sys,zipfile,statistics,math
from collections import Counter,defaultdict,deque
from bisect import bisect_right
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
def sweeps(rx,hz):
    # Use native callback time for both delimiters. Never infer undocumented
    # writes from these observed markers. Ignore the later 206/2022 duplicate.
    arm=opened=epoch=None
    for row in sorted(rx.values(),key=arrival):
        d=row['data'];t=arrival(row);f=d.get('frame')
        if d.get('epoch')!=epoch:
            arm=opened=None;epoch=d.get('epoch')
        if not f or f.get('action')!=13:continue
        k=f['block'],f['address']
        if k==(2,2022):
            arm=t;opened=None
        elif k==(206,2022):
            if arm is not None and 0<=(t-arm)*1000/hz<=50:opened=t
            arm=None
        elif opened is not None and k in ((62,2022),(1,2022),(206,63)):
            # Measure the entire observed interval. Never truncate the
            # evidence at the very timeout under investigation.
            yield opened,t
            opened=None

def arrival(r):return r['data'].get('arrival',r['qpc'])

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
    if groups['hardware_readback']:
        by_id={r['id']:r for r in groups['pipe_send']}
        shown=groups['hardware_readback']
        report('First eligible event to display readback accepted',
               [r['ms']-by_id[r['id']]['firstEventMs'] for r in shown
                if r['id'] in by_id and by_id[r['id']].get('firstEventMs') is not None])
        print('Display sends by source',dict(Counter(r.get('source','editor') for r in groups['display_send'])))
        print('Editor behind intervals',len(groups['editor_behind']),'readback exits',dict(Counter(r['reason'] for r in groups['readback_end'])))
    print('Dropped lines',groups['stop'][-1].get('dropped') if groups['stop'] else '?',h[-1]['data']['dropped'] if h[-1]['evt']=='stop' else '?')
    # Rechecks use the same turn ID. Keep the original queue metric distinct.
    first={}
    for r in groups['worker_start']:
        if r['op']=='turn' and r.get('queueWaitMs') is not None:first.setdefault(r.get('turnId',r['ms']),r['queueWaitMs'])
    report('Queue',list(first.values()))
    if groups['refresh_release']:
        print('Refresh releases',dict(Counter(r['reason'] for r in groups['refresh_release'])))
        report('Refresh wait',[r['waitMs'] for r in groups['refresh_release']])
    report('UIA turn validation',[r['validationMs'] for r in groups['worker_reply'] if r['op']=='turn' and r.get('validationMs') is not None])
    report('First eligible event to engine dispatch',[r['sentMs']-r['firstEventMs'] for r in groups['pipe_send'] if r.get('firstEventMs') is not None])
    report('Engine reply (send result only)',[r['elapsedMs'] for r in groups['pipe_reply']])
    report('WinRT send call',[(r['data']['end']-r['data']['start'])*1000/hz for r in h if r['evt']=='tx'])
    report('Dispatch to candidate input including IPC',[r['elapsedMs'] for r in groups['candidate_response']])
    tx=defaultdict(deque)
    for r in h:
        if r['evt']=='tx':tx[r['data']['id']].append(r['data']['start'])
    rx={r['data']['index']:r for r in h if r['evt']=='rx'}
    report('Receive callback through decode and log enqueue',[(r['qpc']-arrival(r))*1000/hz for r in rx.values() if 'arrival' in r['data']])
    boundaries=list(sweeps(rx,hz));starts=[a for a,b in boundaries]
    def sweep(t):
        i=bisect_right(starts,t)-1
        if i>=0 and t<boundaries[i][1]:return i
    hits=defaultdict(list)
    for r in groups['pipe_send']:
        if r.get('turnId') is None or not tx.get(r.get('id')):continue
        i=sweep(tx[r['id']][0])
        if i is not None:hits[i].append(r['id'])
    report('Observed marker interval (uncapped)',[(b-a)*1000/hz for a,b in boundaries])
    tails=[(cmd,(firstTx-starts[i])*1000/hz,(boundaries[i][1]-firstTx)*1000/hz)
           for i,cmds in hits.items() for cmd in cmds for firstTx in [tx[cmd][0]]
           if (firstTx-starts[i])*1000/hz>=24]
    print('Transmissions after the old 24 ms cutoff and before the end',len(tails))
    for cmd,elapsed,left in tails[:50]:
        print(f'  id={cmd} at {elapsed:.3f} ms, {left:.3f} ms remaining')
    print('Native sweep windows',len(starts),'encoder commands beginning inside',sum(map(len,hits.values())))
    pairs=[];last={}
    for c in groups['candidate_response']:
        last[c['id']]=c
        if c['index'] not in rx or not tx.get(c['id']):continue
        t=tx[c['id']].popleft()
        delay=arrival(rx[c['index']])-t
        if delay>=0:pairs.append(delay*1000/hz)
    report('Transmit to candidate input by frame order (native clock)',pairs)
    print('Unpaired transmit frames',sum(map(len,tx.values())))
    for row in groups['stale_turn']:
        key=row['turnId']
        first=next((i for i in groups['turn_enqueue'] if i['turnId']==key),None)
        if first:
            ticks=first['ticks']+sum(i['ticks'] for i in groups['turn_merge'] if i['turnId']==key)
            print('Expired turn',key,row.get('name'),ticks,'signed ticks at',row['utc'])
    changes=defaultdict(list);missing=0
    for r in groups['edit_value']:
        k=r.get('block'),r.get('address')
        if not all(type(v)==int for v in k):missing+=1;continue
        changes[k].append(r)
    print('Edit observations without a resolved address',missing)
    # Use UTC for cross-process reset exclusion only. Durations stay monotonic.
    resets=sorted(utc(r) for r in groups['cache_reset'])
    base=utc(h[0])
    def segment(t):return bisect_right(resets,base+(t-h[0]['qpc'])*1000/hz)
    for k,rs in changes.items():
        name=rs[0]['name']
        candidates=[r for r in groups['candidate_response'] if r['k']=='%d/%d'%k and r['inRange']]
        if not candidates:continue
        polls=sorted(arrival(r) for r in rx.values() if (f:=r['data'].get('frame')) and f['action']==13 and (f['block'],f['address'])==k)
        print('\n',name,k,'same-action candidates',len(candidates),'display reads',len(polls))
        gaps=[(a,(b-a)*1000/hz) for a,b in zip(polls,polls[1:]) if segment(a)==segment(b)]
        report('Display response interval within same view',[dt for a,dt in gaps])
        long=[(a,dt) for a,dt in gaps if dt>=3000]
        print('Gaps >=3s',len(long),'starting in a sweep with encoder TX',sum(sweep(a) in hits for a,dt in long))
        for a,dt in long:
            print('  Gap at %.3f s, %.2f ms, same-sweep command IDs'%((a-h[0]['qpc'])/hz,dt),hits.get(sweep(a),[]))
            test=[r for r in candidates if r['index'] in rx and a<arrival(rx[r['index']])<a+dt*hz/1000]
            if test:
                print('  Matching write responses during panel gap',len(test),'first',test[0]['text'],'last',test[-1]['text'])
        # Only compare isolated changes. A subsequent detent, reset or navigation
        # closes the window so a different preset cannot appear to confirm one.
        windows=[];render=[];unmatched=0
        barriers=sorted([r['ms'] for r in p if r['event'] in ('cache_reset','encoder_event')])
        for c in candidates:
            if c is not last[c['id']]:continue
            start=c['ms'];i=bisect_right(barriers,start)
            end=barriers[i] if i<len(barriers) else float('inf')
            if end-start<350:continue
            end=min(end,start+3000)
            match=next((r for r in rs if start<=r['ms']<end and norm(r['value'])==norm(c['text']) and 'old' in r),None)
            if not match:unmatched+=1;continue
            windows.append(match['ms']-start)
            shown=next((r for r in groups['display_send'] if match['ms']<=r['ms']<end and r.get('source')!='hardware' and r.get('index')==match['index'] and r.get('name')==match['name'] and norm(r.get('value'))==norm(match['value'])),None)
            if shown:render.append(shown['ms']-match['ms'])
        report('Isolated response to matching Edit caption',windows)
        report('Observed Edit change to Deck send',render)
        print('Unmatched isolated replies',unmatched)
    print('Matches use timing and formatted text. There is no transaction ID or screen capture. Missing or coalesced UIA updates, units and overlapping clients can prevent a match.')
if __name__=='__main__':run(sys.argv[1])
