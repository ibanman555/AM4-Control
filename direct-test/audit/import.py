"""Regenerate anonymized panel fixtures from the original 0.2.53 handoff."""
import csv,json,sys,collections
from pathlib import Path
root=Path(sys.argv[1])
panels=collections.defaultdict(dict)
hidden=bad=total=0
for f in sorted(root.glob('*.csv')):
    for r in csv.DictReader(f.open(encoding='utf-8-sig')):
        total+=1
        if r['status'].startswith('Hidden'):hidden+=1
        if r['status']=='System.Object[]':bad+=1;continue
        key=(r['block'],r.get('scannedModel') or r['model'],r['section'] or '__single__')
        p=(r.get('parameter') or r.get('name'),r['kind'],int(r.get('cabSide') or 0))
        a='/'.join([r['wireBlock'],r['wireAddress']]) if r['wireAddress'] else ''
        # Only display units are needed to resolve controls like Cab Distance.
        unit='cm' if r['value'].strip().endswith('cm') else ''
        # Repeated GEQ/Cab sides were hidden by older clients. Keep each side.
        x=panels[key].setdefault(p,[[],unit,0])
        if a not in x[0]:x[0].append(a)
        x[2]+=1
out=[[b,m,s,[[*k,*v] for k,v in ps.items()]]for (b,m,s),ps in sorted(panels.items())]
Path('audit/panels.json').write_text(json.dumps(dict(raw=total,hidden=hidden,invalid=bad,panels=out),separators=(',',':'))+'\n')
print(len(out),sum(len(x[-1]) for x in out),total,hidden,bad)
