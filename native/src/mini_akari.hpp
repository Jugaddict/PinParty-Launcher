#pragma once
// Akari's ability: a green peg drops an extra ball from the top, drawn as a mini Akari.
// The game's own Multiball makes the ball. This part has no Windows or game code.
#include <cstdint>
namespace pinparty {
struct MiniAkari{
 static constexpr int MAX=8;
 const void* owner=nullptr; // the board logic Akari is playing on
 int depth=0,waiting=0;     // calls of the green-peg function now running, and which one is hers
 struct Ball{const void* at=nullptr;int id=0;} minis[MAX];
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
 // Where she drops from, in the board's 650 by 560 pixels, and how fast.
 struct Drop{float x,y,vx,vy;};
 Drop drop(){
  seed^=seed<<13;seed^=seed>>17;seed^=seed<<5;
  float x=70.0f+float(seed%511);
  return {x,10.0f,x<325?0.6f:-0.6f,1.0f}; // the height the game returns a Spooky Ball to
 }
};
}
