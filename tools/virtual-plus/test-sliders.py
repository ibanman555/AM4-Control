from playwright.sync_api import sync_playwright
import subprocess, socket,struct,time,urllib.request,threading
def take(s,n):
 out=b''
 while len(out)<n:
  part=s.recv(n-len(out))
  if not part: raise EOFError
  out+=part
 return out
from pathlib import Path
sim=subprocess.Popen([str(Path('vp/AM4-Virtual-Plus.exe').resolve())])
try:
 for i in range(40):
  try: urllib.request.urlopen('http://127.0.0.1:17423/').read(); break
  except OSError: time.sleep(.1)
 s=socket.create_connection(('127.0.0.1',3240))
 s.sendall(struct.pack('!HHI',273,32771,0)+b'1-1'.ljust(32,b'\0'))
 assert take(s,8)==struct.pack('!HHI',273,3,0); take(s,312)
 reports=[]
 def read():
  try:
   while True:
    s.sendall(struct.pack('!10I',1,77,65537,1,1,0,512,0,0,0)+bytes(8))
    h=take(s,48);data=take(s,int.from_bytes(h[24:28],'big'))
    reports.append(tuple(struct.unpack('4b',data[5:9])))
  except (OSError,EOFError):pass
 threading.Thread(target=read,daemon=True).start()
 with sync_playwright() as pw:
  b=pw.chromium.launch(channel='msedge')
  page=b.new_page();page.goto('http://127.0.0.1:17423/')
  for col in range(4):
   slider=page.get_by_role('slider').nth(col)
   r=slider.bounding_box();x=r['x']; w=r['width']; y=r['y']+r['height']/2
   for end,want in [(x+w-1,500),(x+1,-500)]:
    start=len(reports)
    page.mouse.move(x+w/2,y);page.mouse.down();page.mouse.move(end,y,steps=8);page.mouse.up()
    page.evaluate('chain');page.wait_for_timeout(120)
    assert slider.input_value()=='0'
    totals=[sum(a[i] for a in reports[start:]) for i in range(4)]
    expected=[0]*4;expected[col]=want
    assert totals==expected,(totals,expected)
  print('PASS actual Chromium drags -> USB/IP reports: four sliders, +500/-500 each, no turn on release')
finally:
 sim.terminate(); sim.wait()
