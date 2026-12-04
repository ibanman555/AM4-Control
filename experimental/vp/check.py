import socket, struct, subprocess, time, urllib.request, json, io
from PIL import Image
from contextlib import closing
def read(s,n):
    out=b''
    while len(out)<n:
        part=s.recv(n-len(out))
        assert part
        out+=part
    return out
def connect(op):
    s=socket.create_connection(('127.0.0.1',3240),2)
    s.sendall(struct.pack('!HHI',273,32768|op,0)+(b'1-1'.ljust(32,b'\0') if op==3 else b''))
    assert read(s,8)==struct.pack('!HHI',273,op,0)
    return s
url='http://127.0.0.1:17423'
def http(path,post=False):
    req=urllib.request.Request(url+path,method='POST' if post else 'GET',headers={'Origin':url,'X-Virtual-Plus':'1'})
    with urllib.request.urlopen(req,timeout=2) as response:return response.read()
def submit(ep,d,n,payload=b'',setup=bytes(8)):
    s.sendall(struct.pack('!10I',1,77,65537,d,ep,0,n,0,0,0)+setup+payload)
def result(d):
    h=read(s,48)
    assert struct.unpack('!II',h[:8])==(3,77) and int.from_bytes(h[20:24],'big')==0
    return read(s,int.from_bytes(h[24:28],'big')) if d else None
proc=subprocess.Popen(['./sim'])
try:
    for _ in range(50):
        try:
            assert b'Virtual Plus' in http('/');break
        except OSError:time.sleep(.03)
    with closing(connect(5)) as q:
        assert read(q,4)==bytes.fromhex('00000001')
        assert read(q,312)[300:304]==bytes.fromhex('0fd90084')
        assert read(q,4)==bytes([3,0,0,0])
    with closing(connect(3)) as s:
        read(s,312)
        for kind,typ in [(1,128),(2,128),(34,129)]:
            submit(0,1,255,setup=struct.pack('<BBHHH',typ,6,kind<<8,0,255));assert len(result(1))>16
        submit(0,1,32,setup=struct.pack('<BBHHH',161,1,774,0,32));assert b'VPAM40000001' in result(1)
        for report_id in (4,5,7):
            submit(0,1,32,setup=struct.pack('<BBHHH',161,1,768+report_id,0,32))
            assert result(1)[6:14]==b'2.0.3.2\0'
        for path,expected in [('key/0/1','0100080001'),('key/0/0','0100080000'),('turn/2/-1','01030500010000ff00'),('turn/0/127','01030500017f000000'),('turn/1/-127','010305000100810000'),('turn/3/26','01030500010000001a'),('push/3/1','010305000000000001'),('push/3/0','010305000000000000'),('touch/5/10/1/5/10','01020a00010005000a00'),('touch/5/10/2/5/10','01020a00020005000a00'),('touch/5/10/3/700/20','01020e00030005000a00bc021400')]:
            submit(1,1,512);http('/input/'+path,True);packet=result(1)
            assert len(packet)==512 and packet.startswith(bytes.fromhex(expected))
            assert not any(packet[4+packet[2]:])
        buf=io.BytesIO();Image.new('RGB',(120,120),'cyan').save(buf,'JPEG');jpg=buf.getvalue()
        for idx,part in enumerate([jpg[:400],jpg[400:]]):
            b=struct.pack('<BBBBHH',2,7,3,idx,len(part),idx)+part
            submit(2,0,len(b),b);result(0)
        assert http('/img/3')==jpg
        b=struct.pack('<BBHHHHBHHB',2,12,200,0,100,100,1,0,len(jpg),0)+jpg
        submit(2,0,len(b),b);result(0)
        assert http('/img/10')==jpg and json.loads(http('/state'))['images'][-1][2:]==[200,0]
    for i in range(30):
        if json.loads(http('/state'))=={'connected':False,'images':[]}:break
        time.sleep(.01)
    else: raise AssertionError('stale state')
    with closing(connect(3)) as s:
        read(s,312)
        submit(0,0,2,b'\x03\xfe',struct.pack('<BBHHH',33,9,771,0,2))
        assert int.from_bytes(read(s,48)[20:24],'big',signed=True)==-32
        assert s.recv(1)==b''
    with socket.create_connection(('127.0.0.1',3240),2) as sock:
        sock.sendall(struct.pack('!HHI',273,32771,0)+b'1-1'.ljust(32,b'\0'))
        assert int.from_bytes(read(sock,8)[4:],'big')!=0
    print('PASS firmware readback and unsupported write stop')
    print('PASS discovery, attach, descriptors, serial, input, image feedback, detach')
finally:proc.terminate();proc.wait()
