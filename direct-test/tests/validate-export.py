"""Review a mapper export offline, never alter a live profile or catalog."""
import json,sys
from pathlib import Path
x=json.loads(Path(sys.argv[1]).read_text(encoding='utf-8-sig'))
assert x['schema']=='AM4-review-1' and x['approval']=='pending'
assert x['firmware'] and x['editVersion']
seen=set()
for r in x['mappings']:
    assert r['status']=='verified' and r['key'] not in seen and not r.get('conditional')
    assert r['address']==r['expected'] and r['probe']['candidates']==[r['address']]
    assert r['restored']['verified'] and r['response']['verified'] and r['value']!=r['directValue']
    assert r['editVersion']==x['editVersion'] and r['firmware']==x['firmware']
    seen.add(r['key'])
print('Review candidates',len(seen),'Nothing installed')
