#pragma once
// Balls and pictures inside Peggle Nights 1.0. Addresses, fields and calling conventions
// come from the notes and source of Peggle Nights Online (MIT, see NOTICES.txt):
// https://github.com/supermandrew/peggleonline
#include <windows.h>
#include <cstring>
namespace pinparty::balls {
constexpr unsigned VTABLE=0x688974,TELEPORT=0x492350,SET_RADIUS=0x492530,DRAW_IMAGE=0x51BE40,IMAGE_CTOR=0x525250,NEW=0x634E7A;
constexpr int LIST=0x770,STEPS=0x794;                             // board: the balls in play, physics steps run
constexpr int KIND=0x10,ID=0xE8,X=0xEC,Y=0xF0,DRAWN_X=0x134,DRAWN_Y=0x138;      // ball
constexpr int SET_VELOCITY=19,DRAW=25;                            // ball functions
constexpr int IMAGE_SIZE=0x6C,BITS_CHANGED=25,CREATE=30,GET_BITS=31; // picture
constexpr int COLORIZE=0x48;                                      // graphics
template<class T> T& at(const void* base,int offset){return *reinterpret_cast<T*>((unsigned char*)base+offset);}
template<class F> F method(const void* object,int slot){return reinterpret_cast<F>((*(void***)object)[slot]);}

// The balls in play. Returns how many, at most max.
inline int list(const void* board,void** out,int max){
 struct Node{Node *next,*prev;void* ball;};
 Node* head=at<Node*>(board,LIST);
 int n=0;
 if(head)for(Node* i=head->next;i&&i!=head&&n<max;i=i->next)out[n++]=i->ball;
 return n;
}
inline bool isBall(const void* b){return b&&at<unsigned>(b,0)==VTABLE&&at<int>(b,KIND)==2;}

__declspec(noinline) inline void teleport(void* ball,float x,float y){
 unsigned f=TELEPORT,stack;
 __asm{
  pushad
  mov stack,esp
  push y
  push x
  mov esi,ball
  call f
  mov esp,stack // right whoever removes the values
  popad
 }
}
__declspec(noinline) inline void setRadius(void* ball,float r){
 unsigned f=SET_RADIUS,stack;
 __asm{
  pushad
  mov stack,esp
  push r
  mov eax,ball
  call f
  mov esp,stack
  popad
 }
}
inline void setVelocity(void* ball,float x,float y){method<void(__thiscall*)(void*,float,float)>(ball,SET_VELOCITY)(ball,x,y);}

struct Rect{int x,y,w,h;};
__declspec(noinline) inline void drawImage(void* graphics,void* image,float x,float y,const Rect* from){
 unsigned f=DRAW_IMAGE,stack;
 __asm{
  pushad
  mov stack,esp
  push from
  push y
  push x
  push image
  mov eax,graphics
  call f
  mov esp,stack // right whoever removes the values
  popad
 }
}
// Makes one of the game's pictures from ARGB pixels. The bridge keeps it until the game closes.
inline void* makeImage(const unsigned* pixels,int w,int h){
 void* image=reinterpret_cast<void*(__cdecl*)(size_t)>(NEW)(IMAGE_SIZE);
 if(!image)return nullptr;
 reinterpret_cast<void*(__thiscall*)(void*)>(IMAGE_CTOR)(image);
 method<void(__thiscall*)(void*,int,int)>(image,CREATE)(image,w,h);
 unsigned* bits=method<unsigned*(__thiscall*)(void*)>(image,GET_BITS)(image);
 if(!bits)return nullptr;
 std::memcpy(bits,pixels,size_t(w)*h*4);
 method<void(__thiscall*)(void*)>(image,BITS_CHANGED)(image);
 return image;
}
}
