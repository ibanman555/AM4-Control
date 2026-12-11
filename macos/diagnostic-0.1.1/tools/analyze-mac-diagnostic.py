#!/usr/bin/env python3
"""Offline analysis of one Mac beta encoder JSONL. NOT a hardware benchmark."""
import json, math, sys, statistics
from pathlib import Path

def stats(data):
    if not data: return None
    data=sorted(data); i=(len(data)-1)*.95; j=math.floor(i)
    return {'n':len(data),'median':round(statistics.median(data),3),'p95':round(data[j]+(i-j)*(data[min(j+1,len(data)-1)]-data[j]),3),'max':round(data[-1],3)}
def analyze(rows):
    e={r['id']:r for r in rows if r.get('event')=='encoder_event' and 'id' in r}
    d={r['id']:r for r in rows if r.get('event')=='diagnostic_dispatch' and r.get('id') in e}
    v={r['id']:r for r in rows if r.get('event')=='display_send' and r.get('id') in e}
    return {'warning':'Diagnostic counter and WebSocket send only; NOT MIDI, hardware or rendered feedback latency.', 'events':len(e),'dispatches':len(d),'display_sends':len(v),'unmatched_dispatch':len(e)-len(d),'event_to_local_dispatch_ms':stats([r['ms']-e[i]['ms'] for i,r in d.items()]),'event_to_display_send_ms':stats([r['ms']-e[i]['ms'] for i,r in v.items()]),'event_signed_ticks':sum(r.get('ticks',0) for r in e.values() if type(r.get('ticks')) is int),'dispatch_accepted_signed_ticks':sum(r.get('ticks',0) for r in d.values() if r.get('accepted') and type(r.get('ticks')) is int),'counter_actual_delta_sum':sum(r.get('delta',0) for r in d.values()),'invalid_events':sum(not r.get('accepted') for r in d.values()),'trace_dropped':sum(r.get('count',0) for r in rows if r.get('event')=='trace_dropped')}
if __name__=='__main__':
    if len(sys.argv)!=2: raise SystemExit('Usage: python3 tools/analyze-mac-diagnostic.py encoder-beta-<pid>-<time>.jsonl')
    rows=[json.loads(l) for l in Path(sys.argv[1]).read_text().splitlines() if l.strip()]
    print(json.dumps(analyze(rows),indent=2))
