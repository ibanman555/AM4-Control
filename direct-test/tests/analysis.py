import sys,tempfile,json,zipfile,io,contextlib
from pathlib import Path
sys.path.insert(0,str(Path(__file__).resolve().parent.parent))
from analyse import run
with tempfile.TemporaryDirectory() as folder:
    path=Path(folder)/'logs.zip'
    def lines(rows):return ''.join(json.dumps(dict(utc='2026-12-13T00:00:00Z',**r))+'\n' for r in rows)
    with zipfile.ZipFile(path,'w') as z:
        z.writestr('plugin.jsonl',lines([
          dict(event='start',ms=0),dict(event='engine_start',ms=0,pid=1),
          dict(event='edit_value',ms=5,block=58,index=1,name='Transient',value=''),
          dict(event='encoder_event',ms=10,ticks=1),dict(event='pipe_send',ms=12,sentMs=12,firstEventMs=10),
          dict(event='candidate_response',id=1,index=4,ms=14,elapsedMs=2,k='58/11',inRange=True,text='5.00'),
          dict(event='edit_value',ms=163,block=58,address=11,index=0,name='Gain',value='5.00',old='4.99'),
          dict(event='display_send',ms=164,index=0,name='Gain',value='5.00'),
          dict(event='encoder_event',ms=400,ticks=2),
          dict(event='candidate_response',id=2,index=5,ms=405,elapsedMs=4,k='58/11',inRange=True,text='5.01'),
          dict(event='candidate_response',id=2,index=6,ms=406,elapsedMs=5,k='58/11',inRange=True,text='5.02'),
          dict(event='stop',ms=650,dropped=0)]))
        z.writestr('engine.jsonl',lines([
          dict(evt='start',qpc=0,data=dict(pid=1,frequency=1000)),
          dict(evt='tx',qpc=12,data=dict(id=1,start=12,end=12)),
          dict(evt='rx',qpc=14,data=dict(index=4,arrival=13,frame=dict(block=58,address=11,action=2))),
          dict(evt='tx',qpc=401,data=dict(id=2,start=401,end=401)),
          dict(evt='tx',qpc=403,data=dict(id=2,start=403,end=403)),
          dict(evt='rx',qpc=404,data=dict(index=5,arrival=402)),
          dict(evt='rx',qpc=405,data=dict(index=6,arrival=404)),
          dict(evt='stop',qpc=650,data=dict(dropped=0))]))
    s=io.StringIO()
    with contextlib.redirect_stdout(s):run(path)
    assert 'matching Edit caption: n=1, median 149.00' in s.getvalue()
    assert 'Deck send: n=1, median 1.00' in s.getvalue()
    assert 'native clock): n=3, median 1.00, p95 1.00' in s.getvalue()
    assert 'without a resolved address 1' in s.getvalue()
    assert 'Unpaired transmit frames 0' in s.getvalue()
    print('PASS partial addresses and ordinal pairing of nudge batches')
    print('PASS cross-process trace analyzer, isolated response to Edit and Deck stages (synthetic input)')

from analyse import sweeps
def marker(t,block,epoch=1,action=13):
    return dict(qpc=t, data=dict(epoch=epoch,arrival=t,frame=dict(block=block,address=2022,action=action)))
rows=[marker(1,2),marker(3,206),marker(9,62),marker(10,206),marker(11,1),
      marker(100,2),marker(137,206),marker(152,62),
      marker(200,2),marker(206,206),marker(208,62,action=2),marker(235,1),
      marker(300,2),marker(301,206),marker(305,62,epoch=2)]
assert list(sweeps(dict(enumerate(rows)),1000))==[(3,9),(137,152),(206,235)]
print('PASS first sweep only, uncapped timing, action filter and USB epoch boundary')
