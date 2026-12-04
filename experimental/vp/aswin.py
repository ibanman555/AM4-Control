import sys,re,ctypes as c
L=c.CDLL('libLLVM-19.so');P=c.c_void_p;S=c.c_char_p;I=c.c_int
def f(n,t,*a):
 v=getattr(L,n);v.argtypes=a;v.restype=t;return v
for s in ['TargetInfo','Target','TargetMC','AsmParser','AsmPrinter']:f('LLVMInitializeX86'+s,None)()
ctx=f('LLVMContextCreate',P)();m=f('LLVMModuleCreateWithNameInContext',P,S,P)(b'virtualplus',ctx)
s=open(sys.argv[1],'rb').read();s=re.sub(rb'^\s*\.(type|size|ident|file|local)\s+.*$',b'',s,flags=re.M);s=re.sub(rb'^\s*\.section\s+\.note.GNU-stack.*$',b'',s,flags=re.M);s=re.sub(rb'\.section\s+\.rodata[^\n]*',b'.section .rdata,"dr"',s);s=re.sub(rb'\.comm\s+([^,]+),(\d+),(\d+)',lambda m:b'.comm '+m[1]+b','+m[2]+b','+str(int(m[3]).bit_length()-1).encode(),s);s=s.replace(b'.string\t',b'.asciz\t');f('LLVMSetModuleInlineAsm2',None,P,S,c.c_size_t)(m,s,len(s))
tr=b'x86_64-pc-windows-msvc';target=P();err=S();f('LLVMGetTargetFromTriple',I,S,c.POINTER(P),c.POINTER(S))(tr,c.byref(target),c.byref(err));tm=f('LLVMCreateTargetMachine',P,P,S,S,S,I,I,I)(target,tr,b'x86-64',b'',2,0,0);f('LLVMSetTarget',None,P,S)(m,tr);rc=f('LLVMTargetMachineEmitToFile',I,P,P,S,I,c.POINTER(S))(tm,m,sys.argv[2].encode(),1,c.byref(err));assert not rc,err.value
