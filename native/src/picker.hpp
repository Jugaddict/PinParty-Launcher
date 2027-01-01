#pragma once
// The rules for choosing a custom character by hand in the game's own select
// screen. No Windows code.
#include "round.hpp"
namespace pinparty {
class CustomPicker{
 Game& game;
 const void* logic=nullptr;
 bool applied=false;
public:
 bool visible=false;
 const Character* chosen=nullptr; // null while an original character is selected
 const Character* failed=nullptr; // could not be loaded on the board now open
 explicit CustomPicker(Game& g):game(g){}
 void tick(const Snapshot& s,bool allowed){
  if(!allowed||!game.nights()||!s.board||s.mode!=QUICK_PLAY||s.duel){
   if(applied)game.disable();
   visible=applied=false;chosen=failed=nullptr;logic=nullptr;return;
  }
  if(s.logic!=logic){
   if(applied)game.disable();
   logic=s.logic;applied=false;chosen=failed=nullptr;
  }
  visible=s.state==CharacterDialog;
  if(visible){
   if(applied){game.disable();applied=false;chosen=nullptr;} // the board was restarted
   return;
  }
  // Play was pressed. A custom ability replaces whichever original character is
  // underneath, so it doesn't matter which one the game has highlighted.
  if(!chosen||applied)return;
  applied=game.enable(*chosen,s.logic);
  if(!applied){failed=chosen;chosen=nullptr;}
 }
 // An automatic round is choosing. It owns the ability from here.
 void hide(){visible=applied=false;chosen=failed=nullptr;logic=nullptr;}
 // Pressing the same one again keeps it. Choosing an original lets it go.
 void press(const Character& c){
  if(!visible||!c.custom())return;
  chosen=&c;failed=nullptr;
  game.clickTile(c.nightsTile);
 }
 void pickerClicked(int x,int y){ // in the game's 800 by 600 coordinates
  if(visible&&x>=224&&x<368&&y>=123&&y<555)chosen=nullptr;
 }
};
// Centre of each custom character's button: first the empty twelfth place of the
// game's two columns, then a third column beside them, from the bottom up.
struct Place{int x,y;};
constexpr int MAX_CUSTOM=7;
constexpr Place customPlace(int index){return index?Place{188,519-72*(index-1)}:Place{332,519};}
}
