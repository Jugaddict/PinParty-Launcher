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
#include "picker.hpp"
#include "mini_akari.hpp"
#include "nights_balls.hpp"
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
bool ownClick=false; // true while the bridge itself is clicking

bool allows(const void* at,size_t size,DWORD protect){
 MEMORY_BASIC_INFORMATION m{};
 return at&&VirtualQuery(at,&m,sizeof m)&&m.State==MEM_COMMIT&&!(m.Protect&PAGE_GUARD)&&
  (m.Protect&protect)&&uintptr_t(at)+size<=uintptr_t(m.BaseAddress)+m.RegionSize;
}
constexpr DWORD CODE=PAGE_EXECUTE_READ|PAGE_EXECUTE_READWRITE|PAGE_EXECUTE_WRITECOPY;
constexpr DWORD READ=CODE|PAGE_READONLY|PAGE_READWRITE|PAGE_WRITECOPY;
bool readable(const void* at,size_t size){return allows(at,size,READ);}
template<class T> T& field(const void* base,int offset){return *reinterpret_cast<T*>(Bytes(base)+offset);}

// ---- Custom abilities ---------------------------------------------------------------
// Two functions are hooked, the first time a custom character is played: the green-peg
// power, and drawing a ball. Peggle Nights
// was built with optimisations that pass values in registers a normal C++ function
// may overwrite, so the power hook saves every register, edits only the power id on
// the stack and passes the call on. Drawing is a virtual function, which is called normally.
constexpr unsigned POWER=0x46E9C0,TURN=0x46B950,CLOSE=0x466E80,GUIDE=0x46AA40;
void* originalPower=nullptr;
MiniAkari mini;
const Character* playing=nullptr; // the custom character whose ability is on
constexpr int MAX_BALLS=32;
void* ballsBefore[MAX_BALLS];int beforeCount=0; // the balls in play before hers was made
void* boardOf(const void* logic){
 if(!readable((void*)layout->app,4))return nullptr;
 Bytes a=*(Bytes*)layout->app;
 Bytes board=readable(a,layout->board+4)?field<Bytes>(a,layout->board):nullptr;
 return readable(board,balls::STEPS+4)&&field<void*>(board,layout->logic)==logic?board:nullptr;
}
extern "C" void __cdecl pinpartyGreen(uint32_t* f){
 // edi esi ebp esp ebx edx ecx eax flags | return ball peg id extra
 int id=int(f[12]),result=mini.enter((void*)f[6],id,f[10]&&f[11]);
 if(result==id)return;
 f[12]=uint32_t(result);shared->greens++;
 beforeCount=-1;
 __try{
  void* board=boardOf(mini.owner);
  if(board)beforeCount=balls::list(board,ballsBefore,MAX_BALLS);
 }__except(EXCEPTION_EXECUTE_HANDLER){}
}
// Multiball has just put its ball beside the first one. Move it to the top.
bool dropMini(){
 if(beforeCount<0)return false;
 void* board=boardOf(mini.owner);void* now[MAX_BALLS];
 int count=board?balls::list(board,now,MAX_BALLS):0;
 for(int i=0;i<count;i++){
  bool known=false;
  for(int j=0;j<beforeCount;j++)known|=now[i]==ballsBefore[j];
  if(known||!balls::isBall(now[i]))continue;
  auto d=mini.drop();
  balls::setRadius(now[i],MiniAkari::RADIUS);
  balls::teleport(now[i],d.x,d.y);
  balls::setVelocity(now[i],d.vx,d.vy);
  mini.add(now[i],balls::at<int>(now[i],balls::ID));
  return true;
 }
 return false;
}
int tries=0; // how often to look again, in case the game adds the ball a little later
void tryDrop(){
 bool done=false;
 __try{done=dropMini();}__except(EXCEPTION_EXECUTE_HANDLER){tries=0;} // the ball then stays a plain split
 if(done){tries=0;shared->minis++;}
 else if(tries>0)tries--;
 else shared->miniFailed++;
}
// Lets a mini Akari who is caught between pegs fall through.
void freeMinis(){
 if(!mini.owner||mini.depth)return;
 __try{
  void* board=boardOf(mini.owner);void* now[MAX_BALLS];
  int count=board?balls::list(board,now,MAX_BALLS):0;
  for(int i=0;i<count;i++)if(balls::isBall(now[i])&&
   mini.stuck(now[i],balls::at<int>(now[i],balls::ID),balls::at<float>(now[i],balls::X),balls::at<float>(now[i],balls::Y),balls::at<uint32_t>(board,balls::STEPS)))
   balls::setRadius(now[i],MiniAkari::PLAIN);
 }__except(EXCEPTION_EXECUTE_HANDLER){}
}
extern "C" void __cdecl pinpartyAfterGreen(){
 if(!mini.leave())return;
 tries=beforeCount<0?0:3;
 tryDrop();
}
__declspec(naked) void onPower(){
 __asm{
  pushfd
  pushad
  cld
  push esp
  call pinpartyGreen
  add esp,4
  popad
  popfd
  push 50504231h // marks the stack, to see whether the game's function removes its own four values
  push dword ptr [esp+20]
  push dword ptr [esp+20]
  push dword ptr [esp+20]
  push dword ptr [esp+20]
  call dword ptr [originalPower]
  pushfd
  pushad
  cld
  call pinpartyAfterGreen
  popad
  popfd
  cmp dword ptr [esp],50504231h
  jne kept
  add esp,4
  ret 16
 kept: // it left them, so the caller expects to remove them
  add esp,20
  ret
 }
}
// Draws her balls with her picture. Every other ball and peg goes straight to the game.
using DrawBall=void(__fastcall*)(void*,void*,void*);
DrawBall originalDraw=nullptr;
bool drawMini(void* ball,void* graphics){
 static void* image=nullptr;
 static int w=0,h=0;
 static bool broken=false;
 if(broken)return false;
 bool colorize=false,changed=false;
 __try{
  if(!image){
   broken=true; // until the picture is ready
   HRSRC r=FindResourceW(self,MAKEINTRESOURCEW(301),(LPCWSTR)RT_RCDATA);
   HGLOBAL loaded=r?LoadResource(self,r):nullptr;
   const int* art=loaded?(const int*)LockResource(loaded):nullptr;
   if(art&&SizeofResource(self,r)>=8+DWORD(art[0]*art[1]*4)){w=art[0];h=art[1];image=balls::makeImage((const unsigned*)(art+2),w,h);}
   if(!image){shared->miniFailed++;return false;}
   broken=false;
  }
  bool& c=balls::at<bool>(graphics,balls::COLORIZE);
  colorize=c;c=false;changed=true;
  balls::Rect all{0,0,w,h};
  balls::drawImage(graphics,image,balls::at<float>(ball,balls::DRAWN_X)-w/2,balls::at<float>(ball,balls::DRAWN_Y)-MiniAkari::MIDDLE,&all);
  c=colorize;
  return true;
 }__except(EXCEPTION_EXECUTE_HANDLER){
  broken=true;shared->miniFailed++;
  if(changed)balls::at<bool>(graphics,balls::COLORIZE)=colorize;
  return false;
 }
}
void __fastcall onDraw(void* ball,void* edx,void* graphics){
 if(mini.owner&&mini.is(ball,balls::at<int>(ball,balls::ID))&&drawMini(ball,graphics))return;
 originalDraw(ball,edx,graphics);
}
bool hookPower(){
 static int state=0; // 0 untried, 1 ready, -1 unavailable
 if(state)return state>0;
 state=-1;
 for(unsigned at:{POWER,balls::TELEPORT,balls::SET_RADIUS,balls::DRAW_IMAGE,balls::IMAGE_CTOR,balls::NEW})if(!allows((void*)at,16,CODE))return false;
 if(!readable((void*)balls::VTABLE,4*(balls::DRAW+1)))return false;
 void* draw=((void**)balls::VTABLE)[balls::DRAW];
 if(!allows(draw,16,CODE))return false;
 if(MH_Initialize()!=MH_OK)return false;
 if(MH_CreateHook((void*)POWER,(void*)onPower,&originalPower)!=MH_OK||
  MH_CreateHook(draw,(void*)onDraw,(void**)&originalDraw)!=MH_OK||MH_EnableHook(MH_ALL_HOOKS)!=MH_OK){
  MH_Uninitialize();return false;
 }
 state=1;return true;
}
// Notes where a memory error happened and lets the game handle it as usual.
LONG CALLBACK noteFault(EXCEPTION_POINTERS* e){
 if(e->ExceptionRecord->ExceptionCode!=EXCEPTION_ACCESS_VIOLATION)return EXCEPTION_CONTINUE_SEARCH;
 static LONG inside=0;
 if(InterlockedExchange(&inside,1))return EXCEPTION_CONTINUE_SEARCH;
 Fault& f=shared->fault;const CONTEXT& c=*e->ContextRecord;
 f.at=c.Eip;f.access=uint32_t(e->ExceptionRecord->ExceptionInformation[0]);f.target=uint32_t(e->ExceptionRecord->ExceptionInformation[1]);
 const uint32_t r[]={c.Eax,c.Ebx,c.Ecx,c.Edx,c.Esi,c.Edi,c.Ebp,c.Esp,c.EFlags};
 std::memcpy(f.registers,r,sizeof r);
 if(readable((void*)c.Esp,sizeof f.stack))std::memcpy(f.stack,(void*)c.Esp,sizeof f.stack);
 if(readable((void*)(c.Eip-8),sizeof f.code))std::memcpy(f.code,(void*)(c.Eip-8),sizeof f.code);
 f.count++;
 InterlockedExchange(&inside,0);
 return EXCEPTION_CONTINUE_SEARCH;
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
  s.board=board;s.logic=logic;s.custom=playing;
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
  ownClick=true;
  SendMessageW(window,WM_MOUSEMOVE,0,at);
  SendMessageW(window,WM_LBUTTONDOWN,MK_LBUTTON,at);
  SendMessageW(window,WM_LBUTTONUP,0,at);
  ownClick=false;
 }
 void clickTile(int tile)override{click(260+72*(tile%2),159+72*(tile/2));}
 void clickPlay()override{click(layout->playX,layout->playY);}
 bool enable(const Character& c,const void* logic)override{
  disable();
  if(!nights()||!hookPower())return false;
  switch(c.ability){
   case Ability::MiniAkari:mini.select(logic,GetTickCount());break;
   default:return false;
  }
  playing=&c;shared->active++;return true;
 }
 void disable()override{mini.clear();playing=nullptr;}
} game;
Round current(game);

// ---- Custom characters in the select screen --------------------------------
// Each gets a small window over the game's picker, which has no room to add more.
CustomPicker picker(game);
struct Tile{const Character* who;HWND window;} tiles[MAX_CUSTOM]{};
int tileCount=0;
HWND bannerWindow=nullptr;
const Character *drawnChoice=nullptr,*drawnFailure=nullptr;
bool addedClip=false;
constexpr COLORREF SELECTED=RGB(60,255,170),PROBLEM=RGB(255,150,120);
void label(HDC dc,RECT r,const wchar_t* text,int height){
 HFONT font=CreateFontW(-height*3/4,0,0,0,FW_BOLD,0,0,0,DEFAULT_CHARSET,0,0,ANTIALIASED_QUALITY,0,L"Arial Narrow");
 HGDIOBJ old=SelectObject(dc,font);
 SetBkMode(dc,TRANSPARENT);SetTextColor(dc,RGB(10,20,40));
 DrawTextW(dc,text,-1,&r,DT_CENTER|DT_VCENTER|DT_SINGLELINE);
 DeleteObject(SelectObject(dc,old));
}
LRESULT CALLBACK bannerProc(HWND w,UINT m,WPARAM a,LPARAM l){
 if(m==WM_PAINT){
  PAINTSTRUCT p;HDC dc=BeginPaint(w,&p);
  RECT r;GetClientRect(w,&r);
  HBRUSH back=CreateSolidBrush(drawnFailure?PROBLEM:SELECTED);FillRect(dc,&r,back);DeleteObject(back);
  wchar_t text[64]=L"";
  if(drawnFailure)swprintf(text,64,L"%ls COULD NOT LOAD  -  restart the level",drawnFailure->name);
  else if(drawnChoice)swprintf(text,64,L"%ls SELECTED  -  press Play",drawnChoice->name);
  label(dc,r,text,r.bottom-6);
  EndPaint(w,&p);return 0;
 }
 return DefWindowProcW(w,m,a,l);
}
// Watches the player's own clicks, to let a custom character go when they pick an original.
WNDPROC gameProc=nullptr;
bool gameUnicode=false;
LRESULT CALLBACK watchClicks(HWND w,UINT m,WPARAM a,LPARAM l){
 if(m==WM_LBUTTONUP&&!ownClick&&picker.visible){
  RECT r{};GetClientRect(w,&r);
  if(r.right&&r.bottom){
   int x=short(LOWORD(l))*800/r.right,y=short(HIWORD(l))*600/r.bottom;
   shared->clickX=x;shared->clickY=y;
   bool had=picker.chosen!=nullptr;
   picker.pickerClicked(x,y);
   if(had&&!picker.chosen)shared->dropped++;
  }
 }
 return gameUnicode?CallWindowProcW(gameProc,w,m,a,l):CallWindowProcA(gameProc,w,m,a,l);
}
LRESULT CALLBACK tileProc(HWND w,UINT m,WPARAM a,LPARAM l){
 const Character* who=(const Character*)GetWindowLongW(w,GWL_USERDATA);
 if(!who)return DefWindowProcW(w,m,a,l);
 if(m==WM_LBUTTONUP){picker.press(*who);shared->chosen++;return 0;}
 if(m==WM_ERASEBKGND)return 1;
 if(m==WM_PAINT){
  bool chosen=picker.chosen==who;
  PAINTSTRUCT p;HDC dc=BeginPaint(w,&p);
  RECT r;GetClientRect(w,&r);
  HBITMAP art=LoadBitmapW(self,MAKEINTRESOURCEW(who->art));
  HDC from=CreateCompatibleDC(dc);HGDIOBJ old=SelectObject(from,art);
  SetStretchBltMode(dc,HALFTONE);SetBrushOrgEx(dc,0,0,nullptr);
  StretchBlt(dc,0,0,r.right,r.bottom,from,0,0,96,96,SRCCOPY);
  SelectObject(from,old);DeleteDC(from);DeleteObject(art);
  HBRUSH edge=CreateSolidBrush(chosen?SELECTED:RGB(70,60,130));
  if(chosen){
   RECT bar=r;bar.top=r.bottom*7/10;
   FillRect(dc,&bar,edge);label(dc,bar,L"SELECTED",bar.bottom-bar.top-4);
  }
  for(int i=0;i<(chosen?5:2);i++){FrameRect(dc,&r,edge);InflateRect(&r,-1,-1);}
  DeleteObject(edge);EndPaint(w,&p);return 0;
 }
 return DefWindowProcW(w,m,a,l);
}
ATOM windowClass(const wchar_t* name,WNDPROC proc,LPCWSTR cursor){
 WNDCLASSW c{};c.lpfnWndProc=proc;c.hInstance=self;c.lpszClassName=name;c.hCursor=LoadCursorW(nullptr,cursor);
 return RegisterClassW(&c);
}
void showBanner(){
 const Character *choice=picker.visible?picker.chosen:nullptr,*failure=picker.failed;
 if(choice==drawnChoice&&failure==drawnFailure)return;
 drawnChoice=choice;drawnFailure=failure;
 for(int i=0;i<tileCount;i++)InvalidateRect(tiles[i].window,nullptr,FALSE);
 if(!choice&&!failure){if(bannerWindow)DestroyWindow(bannerWindow);bannerWindow=nullptr;return;}
 if(bannerWindow){InvalidateRect(bannerWindow,nullptr,FALSE);return;}
 static ATOM kind=windowClass(L"PinParty.Banner",bannerProc,(LPCWSTR)IDC_ARROW);(void)kind;
 RECT r{};GetClientRect(window,&r);
 bannerWindow=CreateWindowW(L"PinParty.Banner",L"PinParty",WS_CHILD|WS_VISIBLE,
  220*r.right/800,6*r.bottom/600,360*r.right/800,32*r.bottom/600,window,nullptr,self,nullptr);
}
void showPicker(){
 if(picker.visible&&!tileCount){
  static ATOM kind=windowClass(L"PinParty.Character",tileProc,(LPCWSTR)IDC_HAND);(void)kind;
  RECT r{};GetClientRect(window,&r);
  int wide=64*r.right/800,high=64*r.bottom/600,place=0;
  for(auto& c:CHARACTERS){
   if(!c.custom()||place==MAX_CUSTOM)continue;
   Place at=customPlace(place++);
   HWND w=CreateWindowW(L"PinParty.Character",c.name,WS_CHILD,
    at.x*r.right/800-wide/2,at.y*r.bottom/600-high/2,wide,high,window,nullptr,self,nullptr);
   if(!w)continue;
   SetWindowLongW(w,GWL_USERDATA,(LONG)&c);ShowWindow(w,SW_SHOWNA);
   tiles[tileCount++]={&c,w};
  }
  if(tileCount)shared->buttonShown++;
 }else if(!picker.visible&&tileCount){
  for(int i=0;i<tileCount;i++)DestroyWindow(tiles[i].window);
  tileCount=0;
 }
 showBanner();
}

// ---- The custom character's picture and power name during play --------------
// Two shaped windows over the original's. Clicks pass through to the game.
// The shapes were measured from a real screenshot, in tenths of the game's 800 by 600.
HWND faceWindow=nullptr,labelWindow=nullptr;
LRESULT CALLBACK artProc(HWND w,UINT m,WPARAM a,LPARAM l){
 if(m==WM_NCHITTEST)return HTTRANSPARENT;
 if(m==WM_ERASEBKGND)return 1;
 if(m==WM_PAINT){
  PAINTSTRUCT p;HDC dc=BeginPaint(w,&p);
  RECT r;GetClientRect(w,&r);
  HBITMAP art=LoadBitmapW(self,MAKEINTRESOURCEW(GetWindowLongW(w,GWL_USERDATA)));
  if(art){
   BITMAP size{};GetObjectW(art,sizeof size,&size);
   HDC from=CreateCompatibleDC(dc);HGDIOBJ old=SelectObject(from,art);
   SetStretchBltMode(dc,HALFTONE);SetBrushOrgEx(dc,0,0,nullptr);
   StretchBlt(dc,0,0,r.right,r.bottom,from,0,0,size.bmWidth,size.bmHeight,SRCCOPY);
   SelectObject(from,old);DeleteDC(from);DeleteObject(art);
  }
  EndPaint(w,&p);return 0;
 }
 return DefWindowProcW(w,m,a,l);
}
constexpr POINT LABEL[]={{3481,277},{3516,242},{3554,209},{3593,179},{3634,152},{3678,128},{3722,106},{3768,88},{3815,73},{3864,62},{3912,53},{3962,48},
  {4011,46},{4061,48},{4110,53},{4159,62},{4207,73},{4254,88},{4300,106},{4345,128},{4388,152},{4429,179},{4469,209},{4506,242},
  {4541,277},{4556,302},{4561,330},{4554,359},{4537,383},{4512,398},{4484,403},{4455,396},{4431,379},{4404,351},{4374,325},{4343,302},
  {4310,280},{4276,261},{4240,244},{4204,230},{4166,218},{4128,208},{4089,202},{4050,198},{4011,196},{3972,198},{3933,202},{3894,208},
  {3856,218},{3819,230},{3782,244},{3747,261},{3712,280},{3679,302},{3648,325},{3619,351},{3591,379},{3567,396},{3539,403},{3510,398},
  {3485,383},{3468,359},{3461,330},{3466,302}};
constexpr RECT FACE{3600,310,4420,1130},LABEL_BOX{3410,0,4610,460},COUNTER{3875,170,4145,360};
HWND showArt(const wchar_t* name,int art,RECT box,HRGN shape,const RECT& client){
 auto x=[&](int v){return v*client.right/8000;};
 auto y=[&](int v){return v*client.bottom/6000;};
 // Leaves out the game's small green-peg counter, which overlaps both.
 HRGN counter=CreateEllipticRgn(x(COUNTER.left),y(COUNTER.top),x(COUNTER.right)+1,y(COUNTER.bottom)+1);
 CombineRgn(shape,shape,counter,RGN_DIFF);DeleteObject(counter);
 OffsetRgn(shape,-x(box.left),-y(box.top));
 static ATOM kind=windowClass(L"PinParty.Portrait",artProc,(LPCWSTR)IDC_ARROW);(void)kind;
 HWND w=CreateWindowW(L"PinParty.Portrait",name,WS_CHILD,x(box.left),y(box.top),x(box.right)-x(box.left),y(box.bottom)-y(box.top),window,nullptr,self,nullptr);
 if(!w){DeleteObject(shape);return nullptr;}
 SetWindowLongW(w,GWL_USERDATA,art);SetWindowRgn(w,shape,FALSE);ShowWindow(w,SW_SHOWNA);
 return w;
}
void showPortrait(const Snapshot& s){
 bool show=playing&&playing->portrait&&layout==&NIGHTS&&s.board&&s.state!=CharacterDialog&&s.state!=InitLevel;
 if(show==(faceWindow!=nullptr))return;
 if(!show){
  DestroyWindow(faceWindow);faceWindow=nullptr;
  if(labelWindow)DestroyWindow(labelWindow);
  labelWindow=nullptr;return;
 }
 RECT r{};GetClientRect(window,&r);
 if(!r.right||!r.bottom)return; // minimised
 faceWindow=showArt(playing->name,playing->portrait,FACE,
  CreateEllipticRgn(FACE.left*r.right/8000,FACE.top*r.bottom/6000,FACE.right*r.right/8000+1,FACE.bottom*r.bottom/6000+1),r);
 if(!faceWindow||!playing->label||labelWindow)return;
 constexpr int N=sizeof LABEL/sizeof *LABEL;
 POINT at[N];
 for(int i=0;i<N;i++)at[i]={LABEL[i].x*r.right/8000,LABEL[i].y*r.bottom/6000};
 labelWindow=showArt(L"Power",playing->label,LABEL_BOX,CreatePolygonRgn(at,N,WINDING),r);
}

void clipGame(){
 // Stops the game from drawing over these windows while they are up.
 bool up=tileCount||bannerWindow||faceWindow;
 LONG style=GetWindowLongW(window,GWL_STYLE);
 if(up&&!(style&WS_CLIPCHILDREN)){SetWindowLongW(window,GWL_STYLE,style|WS_CLIPCHILDREN);addedClip=true;}
 if(!up&&addedClip){SetWindowLongW(window,GWL_STYLE,style&~WS_CLIPCHILDREN);addedClip=false;}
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
 else if(c.round!=current.id)current.start(c.round,Edition(c.edition),c.stage,c.slot,c.character,now,c.manual!=0);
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
 receive(now);
 // A round that chooses for the player owns the select screen. Otherwise the player does.
 Snapshot s=game.read();
 bool failed=picker.failed!=nullptr;
 if(!current.automatic())picker.tick(s,now-beatAt<15000||playing);
 else picker.hide();
 showPicker();
 current.tick(now);
 if(tries>0){if(mini.owner)tryDrop();else tries=0;}
 freeMinis();
 s.custom=playing;showPortrait(s);clipGame();
 if(picker.failed&&!failed)shared->customFailed++;
 shared->boardState=s.board?s.state:-1;shared->basePower=s.power;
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
 if(layout==&NIGHTS){
  const unsigned at[]={POWER,TURN,CLOSE,GUIDE};
  for(int i=0;i<4;i++)if(readable((void*)at[i],48))std::memcpy(shared->code[i],(void*)at[i],48);
 }
 AddVectoredExceptionHandler(0,noteFault);
 gameUnicode=IsWindowUnicode(window)!=0;
 gameProc=gameUnicode?(WNDPROC)SetWindowLongW(window,GWL_WNDPROC,(LONG)watchClicks):(WNDPROC)SetWindowLongA(window,GWL_WNDPROC,(LONG)watchClicks);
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
