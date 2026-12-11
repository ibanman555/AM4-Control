#!/usr/bin/env python3
"""Read Plugin-Latency.jsonl or capture ZIP. Uses stdlib, first event to pipe. No MIDI writes."""
import json,sys,zipfile,math,collections
from pathlib import Path
p=Path(sys.argv[1]); data=zipfile.ZipFile(p).read('Plugin-Latency.jsonl') if p.suffix.lower()=='.zip' else p.read_bytes()
r=[json.loads(line) for line in data.decode('utf-8-sig').splitlines() if line.strip()]
def stats(a):
 a=sorted(a)
 if not a:return None
 def pct(q):
  i=(len(a)-1)*q; j=math.floor(i);return round(a[j]+(a[min(j+1,len(a)-1)]-a[j])*(i-j),2)
 return dict(n=len(a),median=pct(.5),p95=pct(.95),maximum=pct(1))
# Logs from one process/trace; do not combine IDs from unrelated processes.
w={x['turnId']:x for x in r if x['event']=='worker_start' and x.get('op')=='turn' and 'turnId'in x}
s={x['turnId']:x for x in r if x['event']=='pipe_send' and 'turnId'in x}
t=[x for x in r if x['event']=='turn_result' and x.get('turnId') in s and x.get('turnId') in w]
p=[x['elapsedMs'] for x in r if x['event']=='pipe_reply' and 'elapsedMs' in x]
print(json.dumps(dict(turn_results=len(t),dispatch_ms=stats([s[x['turnId']]['ms']-x['firstEventMs'] for x in t]),queue_ms=stats([w[x['turnId']]['ms']-x['firstEventMs'] for x in t]),pipe_reply_ms=stats(p),trace_dropped=sum(x.get('count',0) for x in r if x['event']=='trace_dropped')),indent=2))
