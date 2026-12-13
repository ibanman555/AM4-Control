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
          dict(event='encoder_event',ms=10,ticks=1),dict(event='pipe_send',ms=12,sentMs=12,firstEventMs=10),
          dict(event='candidate_response',id=1,index=4,ms=14,elapsedMs=2,k='58/11',inRange=True,text='5.00'),
          dict(event='edit_value',ms=163,block=58,address=11,index=0,name='Gain',value='5.00',old='4.99'),
          dict(event='display_send',ms=164,index=0,name='Gain',value='5.00'),dict(event='stop',ms=650,dropped=0)]))
        z.writestr('engine.jsonl',lines([
          dict(evt='start',qpc=0,data=dict(pid=1,frequency=1000)),
          dict(evt='tx',qpc=12,data=dict(id=1,start=12,end=12)),
          dict(evt='rx',qpc=14,data=dict(index=4,arrival=13,frame=dict(block=58,address=11,action=2))),
          dict(evt='stop',qpc=650,data=dict(dropped=0))]))
    s=io.StringIO()
    with contextlib.redirect_stdout(s):run(path)
    assert 'matching Edit caption: n=1, median 149.00' in s.getvalue()
    assert 'Deck send: n=1, median 1.00' in s.getvalue()
    assert 'native clock): n=1, median 1.00' in s.getvalue()
    print('PASS cross-process trace analyzer, isolated response to Edit and Deck stages (synthetic input)')
