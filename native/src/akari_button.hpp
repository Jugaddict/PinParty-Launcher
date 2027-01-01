#pragma once
// The rules for choosing Akari by hand from the game's own picker. No Windows code.
#include "round.hpp"
namespace pinparty {
class AkariButton{
 Game& game;
 const void* logic=nullptr;
 bool applied=false;
public:
 bool visible=false,chosen=false,failed=false;
 explicit AkariButton(Game& g):game(g){}
 // While a PinParty round runs, the lobby's choice stands and the button is hidden.
 void tick(const Snapshot& s,bool allowed){
  if(!allowed||!game.nights()||!s.board||s.mode!=QUICK_PLAY||s.duel){
   visible=chosen=applied=false;logic=nullptr;return;
  }
  if(s.logic!=logic){logic=s.logic;chosen=applied=false;}
  visible=s.state==CharacterDialog;
  if(visible){
   if(applied){game.disable();applied=chosen=false;} // the board was restarted
   return;
  }
  // Play was pressed. Her ability replaces whichever original character is
  // underneath, so it doesn't matter which one the game has highlighted.
  if(!chosen||applied)return;
  applied=game.enable(Ability::LunarEcho,s.logic);
  if(!applied){chosen=false;failed=true;}
 }
 // Pressing her again keeps her. Choosing an original character lets her go.
 void press(){
  if(!visible)return;
  chosen=true;failed=false;
  game.clickTile(find("akari")->nightsTile);
 }
 void pickerClicked(int x,int y){ // in the game's 800 by 600 coordinates
  if(visible&&x>=224&&x<368&&y>=123&&y<555)chosen=false;
 }
};
}
