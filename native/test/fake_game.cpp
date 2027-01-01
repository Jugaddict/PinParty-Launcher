// A stand-in for Peggle Nights 1.0. It has the same window size and memory
// layout the bridge expects, but none of the game's code or data. A pass here
// proves the attach, messaging and hook mechanics. It proves nothing about the
// real game.
#define WIN32_LEAN_AND_MEAN
#include <windows.h>
#include <cstdio>
#include <cstdlib>
#include <cstring>
#include <initializer_list>
typedef unsigned char* Bytes;
// Fills the address range that Peggle's code and data occupy. Linked at 0x400000.
#pragma section(".peggle",read,write)
__declspec(allocate(".peggle")) static unsigned char image[0x300000]={0};
static Bytes app,board,logic;
static HWND wnd;
static int tile=-1,phase,ticks,shots;
static bool manual; // --manual: the "player" opens a board without PinParty
static bool locked; // --locked: every character but the first is unavailable
static const int powers[]={1,3,6,4,5,2,9,12,13,7,14};
static int& at(Bytes b,int o){return *(int*)(b+o);}
static void score(int v){at(logic,0x200)=v;at(board,0xfc)=v;}
static void say(const char* s,int a=0,int b=0){printf("GAME %s %d %d\n",s,a,b);fflush(stdout);}
static void __fastcall showBoard(Bytes a,void*,int,int){
 board=(Bytes)calloc(1,0x1000);logic=(Bytes)calloc(1,0x1000);
 at(board,0x720)=(int)logic;at(a,0x864)=(int)board;at(logic,4)=8;phase=1;ticks=0;tile=manual?2:0;
 say("board",at(a,0x7f8),at(a,0x7fc));
}
static void __fastcall doPower(Bytes,void*,void*,void*,int id,int){volatile int pad=id;say("power",pad);}
static void __fastcall beginTurn(Bytes l,void*){volatile Bytes keep=l;(void)keep;say("turn");}
static char* __fastcall closeLogic(Bytes l,void*){volatile Bytes keep=l;(void)keep;say("closed");return nullptr;}
static bool badGuide; // --badguide: granting the guide fails
static void __fastcall activate(Bytes,void*,int id,int n){if(badGuide)*(volatile int*)0=1;say("activate",id,n);}
// Calls the green-peg function as optimised code does, with live values in every register.
static unsigned powerAt=0x46E9C0,seen[6];
static void* powerBody=(void*)doPower;
__declspec(naked) static void receivePower(){__asm{
 mov seen[0],eax
 mov seen[4],ebx
 mov seen[8],edx
 mov seen[12],esi
 mov seen[16],edi
 mov seen[20],ebp
 jmp dword ptr [powerBody]
}}
__declspec(naked) static void __cdecl callPower(Bytes,void*,void*,int){__asm{
 push ebx
 push esi
 push edi
 push ebp
 mov eax,[esp+32]
 mov edx,[esp+28]
 mov ebx,[esp+24]
 mov ecx,[esp+20]
 push 0
 push eax
 push edx
 push ebx
 mov eax,0xA1
 mov ebx,0xB2
 mov edx,0xC3
 mov esi,0xD4
 mov edi,0xE5
 mov ebp,0xF6
 call dword ptr [powerAt]
 pop ebp
 pop edi
 pop esi
 pop ebx
 ret
}}
static void green(int id){
 memset(seen,0,sizeof seen);callPower(logic,&app,&board,id);
 const unsigned want[]={0xA1,0xB2,0xC3,0xD4,0xE5,0xF6};
 if(memcmp(seen,want,sizeof want))say("registers lost");
}
// Peggle's functions live at fixed addresses, so jump from there to ours.
static void jump(unsigned from,void* to){Bytes p=(Bytes)from;*p=0xE9;*(int*)(p+1)=(int)((Bytes)to-p-5);memset(p+5,0x90,11);}
typedef void(__fastcall*Turn)(Bytes,void*);
typedef char*(__fastcall*Close)(Bytes,void*);
static void CALLBACK play(HWND,UINT,UINT_PTR,DWORD){
 ticks++;
 if(manual&&phase==0&&ticks==30){at(app,0x7f4)=2;((void(__fastcall*)(Bytes,void*,int,int))0x42E1D0)(app,0,1,0);}
 if(phase==1&&ticks==5){at(logic,4)=9;phase=2;}
 if(phase==3){
  if(ticks%10)return;
  switch(shots++){
   case 0:at(logic,4)=1;break;
   case 1:at(logic,4)=2;score(1000);green(0);green(5);break;
   case 2:at(logic,4)=1;((Turn)0x46B950)(logic,0);break;
   case 3:score(25000);((Turn)0x46B950)(logic,0);break;
   case 4:at(logic,4)=5;score(75000);break;
   case 5:score(125000);break;
   case 12:((Close)0x466E80)(logic,0);at(app,0x864)=0;phase=0;shots=0;say("menu");break;
  }
 }
}
static LRESULT CALLBACK proc(HWND w,UINT m,WPARAM a,LPARAM l){
 if(m==WM_LBUTTONUP&&phase==2){
  int x=(short)LOWORD(l),y=(short)HIWORD(l);
  if(x>=224&&x<368&&y>=123&&y<555){int t=(y-123)/72*2+(x-224)/72;if(!locked)tile=t;say("tile",t);}
  else if(y>520&&x>440&&x<510){at(logic,0x250)=powers[tile];at(logic,4)=8;phase=3;ticks=0;say("play",tile);}
 }
 if(m==WM_DESTROY)PostQuitMessage(0);
 return DefWindowProcA(w,m,a,l);
}
static LONG WINAPI crashed(EXCEPTION_POINTERS* e){say("crash",(int)e->ExceptionRecord->ExceptionAddress,(int)e->ExceptionRecord->ExceptionCode);ExitProcess(3);}
int main(int argc,char** argv){
 SetUnhandledExceptionFilter(crashed);
 badGuide=argc>2;
 manual=argc>1&&!strcmp(argv[1],"--manual");
 locked=manual||(argc>1&&!strcmp(argv[1],"--locked"));
 if((unsigned)image>0x42E000||(unsigned)image+sizeof image<0x6D0000){say("memory",(int)image);return 1;}
 strcpy((char*)0x6851D0,"Peggle Nights");
 app=(Bytes)calloc(1,0x1000);*(Bytes*)0x6CBE10=app;
 at(app,0x934)=(int)app;at(app,0x878)=(int)app;
 jump(0x42E1D0,(void*)showBoard);jump(0x46E9C0,(void*)receivePower);jump(0x46B950,(void*)beginTurn);
 jump(0x466E80,(void*)closeLogic);jump(0x46AA40,(void*)activate);
 WNDCLASSA c{};c.lpfnWndProc=proc;c.lpszClassName="Fake";c.hInstance=GetModuleHandleA(nullptr);RegisterClassA(&c);
 RECT r{0,0,800,600};AdjustWindowRect(&r,WS_OVERLAPPEDWINDOW,FALSE);
 wnd=CreateWindowA("Fake","Peggle Nights Deluxe 1.0",WS_OVERLAPPEDWINDOW|WS_VISIBLE,0,0,r.right-r.left,r.bottom-r.top,0,0,c.hInstance,0);
 SetTimer(wnd,1,100,play);say("ready");
 MSG m;while(GetMessageA(&m,0,0,0)>0){TranslateMessage(&m);DispatchMessageA(&m);}
}
