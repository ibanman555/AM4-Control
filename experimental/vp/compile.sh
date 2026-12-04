set -eu
for defs in 'KERNEL32 ExitProcess Sleep' 'SHELL32 ShellExecuteA' 'WS2_32 WSAStartup closesocket bind listen recv send select setsockopt socket accept htons htonl' 'msvcrt puts memcpy memmove memset memcmp free realloc strlen strcmp strncmp strcpy strstr sscanf sprintf strtol'; do
 set -- $defs; dll=$1; shift
 { echo "LIBRARY $dll.dll";echo EXPORTS;for s;do echo "$s";done;} > "$dll.def"
 { for s;do echo ".globl $s";echo "$s:";echo ret;done;} > stub.s
 python aswin.py stub.s stub.obj
 ld -mi386pep -shared "$dll.def" stub.obj -o "$dll.dll" --out-implib "$dll.a"
done
gcc -DWINBUILD -S -O2 -fno-asynchronous-unwind-tables -fno-stack-protector -fno-builtin -fno-jump-tables -fno-tree-switch-conversion -mabi=ms -mno-red-zone -fpie app.c -o win.s
sed -i 's/__isoc99_sscanf/sscanf/g;s/__isoc23_strtol/strtol/g' win.s
python aswin.py win.s win.obj
ld -mi386pep --stack 2097152,131072 --subsystem console -e start win.obj KERNEL32.a SHELL32.a WS2_32.a msvcrt.a -o ../AM4-Virtual-Plus.exe
