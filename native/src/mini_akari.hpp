#pragma once
// Akari's ability: a green peg drops an extra ball from the top, drawn as a mini Akari.
// The game's own Multiball makes the ball. This part has no Windows or game code.
#include <cstdint>
namespace pinparty {
struct MiniAkari{
 static constexpr int MAX=8;
 const void* owner=nullptr; // the board logic Akari is playing on
 int depth=0,waiting=0;     // calls of the green-peg function now running, and which one is hers
 // The game's balls are round. This circle fits her 40 by 48 picture best, with its
 // middle 23 pixels below the picture's top.
 static constexpr float RADIUS=19,PLAIN=6;
 static constexpr int MIDDLE=23;
 static constexpr uint32_t STUCK_STEPS=200;
 struct Ball{const void* at=nullptr;int id=0;float x=0,y=0;uint32_t since=0;bool seen=false,small=false;} minis[MAX];
 int next=0;
 uint32_t seed=1;
 void select(const void* logic,uint32_t s=1){*this={};owner=logic;seed=s|1;}
 void clear(){select(nullptr);}
 // The game asks for "this character's own green power" with id 0. Explicit ids
 // are the game's internal follow-ups and must pass through untouched.
 int enter(const void* logic,int id,bool ballAndPeg){
  depth++;
  if(!owner||logic!=owner||id!=0||!ballAndPeg||waiting)return id;
  waiting=depth;
  return 3; // Multiball
 }
 // True when the call that returns is the one that made her extra ball.
 bool leave(){
  bool hers=waiting&&waiting==depth;
  if(hers)waiting=0;
  if(depth>0)depth--;
  return hers;
 }
 // A ball's memory can be used again for another ball, so its number is checked too.
 void add(const void* ball,int id){minis[next]={ball,id};next=(next+1)%MAX;}
 bool is(const void* ball,int id)const{
  for(auto& m:minis)if(m.at==ball&&m.id==id&&ball)return true;
  return false;
 }
 // True once, when she has hardly moved for about two seconds of play. The game's own steps
 // are counted, so a pause doesn't add to it. She is wider than many gaps between
 // pegs, so she then shrinks to a plain ball's size and falls through.
 bool stuck(const void* ball,int id,float x,float y,uint32_t step){
  for(auto& m:minis){
   if(m.at!=ball||m.id!=id||!ball||m.small)continue;
   float dx=x-m.x,dy=y-m.y;
   if(!m.seen||dx*dx+dy*dy>16){m.x=x;m.y=y;m.since=step;m.seen=true;return false;}
   return m.small=step-m.since>=STUCK_STEPS;
  }
  return false;
 }
 // Where she drops from, in the board's 650 by 560 pixels, and how fast.
 struct Drop{float x,y,vx,vy;};
 Drop drop(){
  seed^=seed<<13;seed^=seed>>17;seed^=seed<<5;
  float x=70.0f+float(seed%511);
  return {x,RADIUS+5,x<325?0.6f:-0.6f,1.0f}; // just inside the top
 }
};
}
