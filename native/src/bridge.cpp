// PinPartyBridge.dll. Runs inside the game that Steam started and only on the
// game's own window thread. PinParty.exe attaches it with SetWindowsHookEx.
//
// Addresses come from PeggleCommunity/haggle 9faa039 and Moonfall 0.6.0-beta.1
// and apply to Peggle Deluxe 1.01 and Peggle Nights 1.0 only. Every read is
// checked, and anything unexpected ends the round instead of guessing.
#define WIN32_LEAN_AND_MEAN
#include <windows.h>
#include <cstdio>
#include <cstring>
#include <initializer_list>
#include "MinHook.h"
#include "round.hpp"
#include "akari_button.hpp"
#include "lunar_echo.hpp"
using namespace pinparty;
namespace {
using Bytes=unsigned char*;
struct Layout{
 Edition edition;
 unsigned label;const char* name;      // text that identifies the build
 unsigned app;                         // pointer to the application object
 int mode,board,profile,menu;          // fields of the application object
 int logic;                            // field of the board
 int duel,power;                       // fields of the board logic, -1 if unknown
 unsigned showBoard;
 int playX,playY;
};
constexpr Layout DELUXE{Edition::Deluxe,0x5D675C,"Peggle Deluxe ",0x687394,0x760,0x7b8,0x878,-1,0x154,0x128,-1,0x42F860,474,497};
constexpr Layout NIGHTS{Edition::Nights,0x6851D0,"Peggle Nights",0x6CBE10,0x7f4,0x864,0x934,0x878,0x720,0x1ac,0x250,0x42E1D0,474,536};
const Layout* layout=nullptr;
HMODULE self=nullptr;
HWND window=nullptr;
Shared* shared=nullptr;

bool allows(const void* at,size_t size,DWORD protect){
 MEMORY_BASIC_INFORMATION m{};
 return at&&VirtualQuery(at,&m,sizeof m)&&m.State==MEM_COMMIT&&!(m.Protect&PAGE_GUARD)&&
  (m.Protect&protect)&&uintptr_t(at)+size<=uintptr_t(m.BaseAddress)+m.RegionSize;
}
constexpr DWORD CODE=PAGE_EXECUTE_READ|PAGE_EXECUTE_READWRITE|PAGE_EXECUTE_WRITECOPY;
constexpr DWORD READ=CODE|PAGE_READONLY|PAGE_READWRITE|PAGE_WRITECOPY;
bool readable(const void* at,size_t size){return allows(at,size,READ);}
template<class T> T& field(const void* base,int offset){return *reinterpret_cast<T*>(Bytes(base)+offset);}

// ---- Akari ---------------------------------------------------------------
// The three functions below are hooked the first time Akari is chosen, and
// behave exactly like the originals unless she is playing the current board.
using PowerFn=void(__fastcall*)(void*,void*,void*,void*,int,int);
using TurnFn=void(__fastcall*)(void*,void*);
using CloseFn=char*(__fastcall*)(void*,void*);
PowerFn originalPower;TurnFn originalTurn;CloseFn originalClose;
LunarEcho echo;
constexpr unsigned POWER=0x46E9C0,TURN=0x46B950,CLOSE=0x466E80,GUIDE=0x46AA40;
void __fastcall onPower(void* logic,void* edx,void* ball,void* peg,int id,int extra){
 int result=echo.green(logic,id,ball&&peg);
 if(result!=id)shared->greens++;
 originalPower(logic,edx,ball,peg,result,extra);
}
void __fastcall onTurn(void* logic,void* edx){
 originalTurn(logic,edx);
 if(!echo.turn(logic))return;
 shared->guides++;
 reinterpret_cast<void(__thiscall*)(void*,int,int)>(GUIDE)(logic,SuperGuide,1);
}
char* __fastcall onClose(void* logic,void* edx){
 if(logic==echo.owner)echo.clear();
 return originalClose(logic,edx);
}
bool hookAkari(){
 static int state=0; // 0 untried, 1 ready, -1 unavailable
 if(state)return state>0;
 state=-1;
 for(unsigned at:{POWER,TURN,CLOSE,GUIDE})if(!allows((void*)at,16,CODE))return false;
 if(MH_Initialize()!=MH_OK)return false;
 if(MH_CreateHook((void*)POWER,(void*)onPower,(void**)&originalPower)!=MH_OK||
    MH_CreateHook((void*)TURN,(void*)onTurn,(void**)&originalTurn)!=MH_OK||
    MH_CreateHook((void*)CLOSE,(void*)onClose,(void**)&originalClose)!=MH_OK||
    MH_EnableHook(MH_ALL_HOOKS)!=MH_OK){MH_Uninitialize();return false;}
 state=1;return true;
}

// ---- Game ----------------------------------------------------------------
struct Peggle:Game{
 int pair=-1;             // Deluxe score fields, once identified
 const void* pairBoard=nullptr;
 bool nights()const override{return layout->edition==Edition::Nights;}
 bool scoreIsExperimental()const override{return !nights();}
 static Bytes app(){
  if(!readable((void*)layout->app,4))return nullptr;
  Bytes a=*(Bytes*)layout->app;
  return readable(a,layout->profile+4)?a:nullptr;
 }
 Snapshot read()override{
  Snapshot s;
  Bytes a=app();
  if(!a)return s;
  Bytes board=field<Bytes>(a,layout->board);
  if(!board){
   pair=-1;pairBoard=nullptr;
   s.atMenu=field<void*>(a,layout->profile)&&(layout->menu<0||field<void*>(a,layout->menu));
   return s;
  }
  if(!readable(board,layout->logic+4))return s;
  Bytes logic=field<Bytes>(board,layout->logic);
  if(!readable(logic,nights()?0x25c:0x188))return s;
  s.board=board;s.logic=logic;
  s.mode=field<int>(a,layout->mode);
  s.stage=field<int>(a,layout->mode+4);
  s.slot=field<int>(a,layout->mode+8);
  s.state=field<int>(logic,4);
  s.duel=field<int>(logic,layout->duel)!=0;
  if(layout->power>=0)s.power=field<int>(logic,layout->power);
  s.score=nights()?nightsScore(board,logic):deluxeScore(board,logic);
  return s;
 }
 static int nightsScore(Bytes board,Bytes logic){
  int value=field<int>(logic,0x200);
  return readable(board,0x100)&&value==field<int>(board,0xfc)?value:-1;
 }
 // Deluxe's score fields are not documented. Accept only one pair of equal
 // player-total and on-screen values, then keep to that pair for this board.
 int deluxeScore(Bytes board,Bytes logic){
  if(board!=pairBoard){pair=-1;pairBoard=board;}
  if(pair>=0){
   int value=field<int>(logic,pair>>16);
   return value==field<int>(board,pair&65535)?value:-1;
  }
  int found=-1,score=0;
  for(int a=0x174;a<=0x184;a+=4){
   int value=field<int>(logic,a);
   if(value<100||value>999999999||value%10)continue;
   for(int b=0xdc;b<=0xf4;b+=4)if(field<int>(board,b)==value){
    if(found!=-1)return -1;
    found=(a<<16)|b;score=value;
   }
  }
  if(found>=0)pair=found;
  return score;
 }
 void openBoard(int stage,int slot)override{
  Bytes a=app();
  if(!a||!allows((void*)layout->showBoard,16,CODE))return;
  field<int>(a,layout->mode)=QUICK_PLAY;
  field<int>(a,layout->mode+4)=stage;
  field<int>(a,layout->mode+8)=slot;
  reinterpret_cast<void(__thiscall*)(void*,int,int)>(layout->showBoard)(a,1,0);
 }
 // Input goes to this one window, in the game's own 800 by 600 coordinates.
 static void click(int x,int y){
  RECT r{};GetClientRect(window,&r);
  LPARAM at=MAKELPARAM(x*r.right/800,y*r.bottom/600);
  SendMessageW(window,WM_MOUSEMOVE,0,at);
  SendMessageW(window,WM_LBUTTONDOWN,MK_LBUTTON,at);
  SendMessageW(window,WM_LBUTTONUP,0,at);
 }
 void clickTile(int tile)override{click(260+72*(tile%2),159+72*(tile/2));}
 void clickPlay()override{click(layout->playX,layout->playY);}
 bool enable(Ability ability,const void* logic)override{
  if(ability!=Ability::LunarEcho||!nights()||!hookAkari())return false;
  echo.select(logic);shared->akariActive++;return true;
 }
 void disable()override{echo.clear();}
} game;
Round current(game);

// ---- Akari's button --------------------------------------------------------
// Sits in the twelfth, empty place of the game's two-column picker.
AkariButton button(game);
HWND tileWindow=nullptr;
bool addedClip=false;
LRESULT CALLBACK tileProc(HWND w,UINT m,WPARAM a,LPARAM l){
 if(m==WM_LBUTTONUP){button.press();if(button.chosen)shared->akariChosen++;InvalidateRect(w,nullptr,FALSE);return 0;}
 if(m==WM_ERASEBKGND)return 1;
 if(m==WM_PAINT){
  PAINTSTRUCT p;HDC dc=BeginPaint(w,&p);
  RECT r;GetClientRect(w,&r);
  static HBITMAP art=LoadBitmapW(self,MAKEINTRESOURCEW(101));
  HDC from=CreateCompatibleDC(dc);HGDIOBJ old=SelectObject(from,art);
  SetStretchBltMode(dc,HALFTONE);SetBrushOrgEx(dc,0,0,nullptr);
  StretchBlt(dc,0,0,r.right,r.bottom,from,0,0,96,96,SRCCOPY);
  SelectObject(from,old);DeleteDC(from);
  HBRUSH edge=CreateSolidBrush(button.chosen?RGB(90,255,225):RGB(70,60,130));
  for(int i=0;i<(button.chosen?4:2);i++){FrameRect(dc,&r,edge);InflateRect(&r,-1,-1);}
  DeleteObject(edge);EndPaint(w,&p);return 0;
 }
 return DefWindowProcW(w,m,a,l);
}
void showButton(){
 if(button.visible==(tileWindow!=nullptr))return;
 if(!button.visible){
  DestroyWindow(tileWindow);tileWindow=nullptr;
  if(addedClip)SetWindowLongW(window,GWL_STYLE,GetWindowLongW(window,GWL_STYLE)&~WS_CLIPCHILDREN);
  addedClip=false;return;
 }
 static ATOM kind=0;
 if(!kind){
  WNDCLASSW c{};c.lpfnWndProc=tileProc;c.hInstance=self;c.lpszClassName=L"PinParty.Akari";
  c.hCursor=LoadCursorW(nullptr,(LPCWSTR)IDC_HAND);kind=RegisterClassW(&c);
 }
 RECT r{};GetClientRect(window,&r);
 int wide=64*r.right/800,high=64*r.bottom/600;
 tileWindow=CreateWindowW(L"PinParty.Akari",L"Akari",WS_CHILD|WS_VISIBLE,
  332*r.right/800-wide/2,519*r.bottom/600-high/2,wide,high,window,nullptr,self,nullptr);
 LONG style=GetWindowLongW(window,GWL_STYLE);
 // Stops the game from drawing over the button while it is up.
 if(tileWindow)shared->buttonShown++;
 if(tileWindow&&!(style&WS_CLIPCHILDREN)){SetWindowLongW(window,GWL_STYLE,style|WS_CLIPCHILDREN);addedClip=true;}
}

// ---- Link to PinParty.exe ------------------------------------------------
uint32_t handled=0,lastBeat=0,beatAt=0;
void receive(uint32_t now){
 uint32_t seen=shared->companionBeat;
 if(seen!=lastBeat){lastBeat=seen;beatAt=now;}
 else if(current.active()&&now-beatAt>15000)current.stop(); // PinParty was closed
 Command c;
 uint32_t before=shared->command.sequence;
 MemoryBarrier();
 std::memcpy(&c,&shared->command,sizeof c);
 MemoryBarrier();
 if((before&1)||before!=shared->command.sequence||before==handled)return;
 handled=before;
 c.character[sizeof c.character-1]=0;
 if(!c.round)current.stop();
 else if(c.round!=current.id)current.start(c.round,Edition(c.edition),c.stage,c.slot,c.character,now);
}
void publish(){
 Status s=shared->status,next=s;
 next.round=current.id;next.phase=uint32_t(current.phase);next.error=uint32_t(current.error);
 next.flags=current.flags;next.score=current.score;next.power=current.power;
 next.stage=current.seenStage;next.slot=current.seenSlot;
 shared->bridgeBeat++;
 if(!std::memcmp(&s,&next,sizeof s))return;
 next.sequence=s.sequence+1;
 shared->status.sequence=next.sequence;
 MemoryBarrier();
 std::memcpy(&shared->status.round,&next.round,sizeof next-4);
 MemoryBarrier();
 shared->status.sequence=next.sequence+1;
}
void step(){
 uint32_t now=GetTickCount();
 receive(now);current.tick(now);
 button.tick(game.read(),!current.active()&&now-beatAt<15000);showButton();
 publish();
}
bool busy=false;
void CALLBACK onTimer(HWND w,UINT,UINT_PTR id,DWORD){
 if(busy)return; // the game can pump messages while a board loads
 busy=true;
#ifdef _MSC_VER
 __try{step();}
 __except(EXCEPTION_EXECUTE_HANDLER){KillTimer(w,id);current.fail(Error::Fault);publish();}
#else
 (void)w;(void)id;step();
#endif
 busy=false;
}
const Layout* recognise(){
 for(auto l:{&NIGHTS,&DELUXE})
  if(readable((void*)l->label,strlen(l->name))&&!memcmp((void*)l->label,l->name,strlen(l->name)))return l;
 return nullptr;
}
BOOL CALLBACK findWindow(HWND w,LPARAM){
 wchar_t title[128]{};
 GetWindowTextW(w,title,128);
 if(!IsWindowVisible(w)||GetWindow(w,GW_OWNER)||!wcsstr(title,L"Peggle"))return TRUE;
 window=w;return FALSE;
}
void attach(){
 static bool tried=false;
 if(tried)return;
 wchar_t name[64];
 swprintf(name,64,L"Local\\PinPartyBridge-%lu",(unsigned long)GetCurrentProcessId());
 HANDLE map=OpenFileMappingW(FILE_MAP_WRITE,FALSE,name);
 if(!map)return; // not started by PinParty
 if(!shared)shared=(Shared*)MapViewOfFile(map,FILE_MAP_WRITE,0,0,sizeof(Shared));
 CloseHandle(map); // the view keeps the memory alive
 if(!shared||shared->magic!=MAGIC||shared->version!=VERSION)return;
 EnumThreadWindows(GetCurrentThreadId(),findWindow,0);
 layout=recognise();
 if(!layout||!window){
  shared->status.error=uint32_t(Error::UnsupportedGame);
  shared->status.phase=uint32_t(Phase::Failed);
  shared->status.sequence+=2;return; // perhaps a start-up window: may be retried
 }
 tried=true;
 // Stay loaded after PinParty removes its hook, because the timer lives here.
 HMODULE pinned;
 GetModuleHandleExW(GET_MODULE_HANDLE_EX_FLAG_PIN|GET_MODULE_HANDLE_EX_FLAG_FROM_ADDRESS,(LPCWSTR)self,&pinned);
 if(!SetTimer(window,0x5050,100,onTimer))return;
 shared->edition=uint32_t(layout->edition);
}
}
extern "C" LRESULT CALLBACK PinPartyHook(int code,WPARAM w,LPARAM l){
 if(code==HC_ACTION)attach();
 return CallNextHookEx(nullptr,code,w,l);
}
BOOL WINAPI DllMain(HINSTANCE module,DWORD reason,LPVOID){
 if(reason==DLL_PROCESS_ATTACH){self=module;DisableThreadLibraryCalls(module);}
 return TRUE;
}
