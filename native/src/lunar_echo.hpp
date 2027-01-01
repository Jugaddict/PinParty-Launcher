#pragma once
// Akari's ability: green splits the ball, and the next turn gets the guide.
namespace pinparty {
struct LunarEcho{
 static constexpr int PRE_SHOT=1,LEVEL_DONE=5;
 const void* owner=nullptr; // the board logic Akari is playing on
 bool armed=false,shotSeen=false;
 void select(const void* logic){owner=logic;armed=shotSeen=false;}
 void clear(){select(nullptr);}
 // The game asks for "this character's own green power" with id 0. Explicit ids
 // are the game's internal follow-ups and must pass through untouched.
 int green(const void* logic,int id,bool ballAndPeg){
  if(!owner||logic!=owner||id!=0||!ballAndPeg)return id;
  armed=true;shotSeen=false;
  return 3; // Multiball
 }
 // Call with each reading of the board. True once, when the next turn is ready to aim.
 bool nextTurn(const void* logic,int state){
  if(!armed)return false;
  if(logic!=owner||state==LEVEL_DONE){armed=false;return false;}
  if(state!=PRE_SHOT){shotSeen=true;return false;}
  if(!shotSeen)return false;
  armed=false;
  return true;
 }
};
}
