"""Aggregate only. Run locally against a plugin.jsonl. No installation, no upload."""
import sys,json,statistics,collections
rows=[json.loads(line) for line in open(sys.argv[1],encoding='utf8')]
time=lambda r:round((r['ms']-rows[0]['ms'])/1000,4)
reply=next(r for r in rows if r['event']=='worker_reply')
print('Online',time(next(r for r in rows if r['event']=='engine_state' and r['state']=='connected')))
print('First reply',time(reply),'request ms',round(reply['elapsedMs'],3))
print('Prior timeouts',sum(r['event']=='worker_timeout' and r['ms']<reply['ms'] for r in rows))
samples=[r['elapsedMs']for r in rows if r['event']=='worker_reply'and r.get('op')=='visibleFeedback'and r.get('samples')]
print('Feedback samples',len(samples),'median',statistics.median(samples or [None]))
print('Engine exit codes',[r.get('code')for r in rows if r['event']=='engine_exit'])
print('Accepted for validation',collections.Counter((r['model'],r['name'])for r in rows if r['event']=='turn_eligible' and r['name'] in ['Bypass','Bright']))
print('Outcomes',collections.Counter((r.get('name'),r.get('result'))for r in rows if r['event']=='turn_result'))
