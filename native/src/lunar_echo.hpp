#pragma once
// Akari's ability: green splits the ball, and the next turn gets the guide.
namespace pinparty {
struct LunarEcho{
 const void* owner=nullptr; // the board logic Akari is playing on
 bool armed=false;
 void select(const void* logic){owner=logic;armed=false;}
 void clear(){owner=nullptr;armed=false;}
 // The game asks for "this character's own green power" with id 0. Explicit ids
 // are the game's internal follow-ups and must pass through untouched.
 int green(const void* logic,int id,bool ballAndPeg){
  if(!owner||logic!=owner||id!=0||!ballAndPeg)return id;
  armed=true;
  return 3; // Multiball
 }
 bool turn(const void* logic){
  if(!armed||logic!=owner)return false;
  armed=false;
  return true;
 }
};
}
