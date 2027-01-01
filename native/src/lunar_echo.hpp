#pragma once
// Akari's ability: a green peg splits the ball. It is due to be redesigned.
namespace pinparty {
struct LunarEcho{
 const void* owner=nullptr; // the board logic Akari is playing on
 void select(const void* logic){owner=logic;}
 void clear(){owner=nullptr;}
 // The game asks for "this character's own green power" with id 0. Explicit ids
 // are the game's internal follow-ups and must pass through untouched.
 int green(const void* logic,int id,bool ballAndPeg)const{
  return owner&&logic==owner&&id==0&&ballAndPeg?3:id; // Multiball
 }
};
}
