#pragma once
// The rules for choosing Akari by hand from the game's own picker. No Windows code.
#include "round.hpp"
namespace pinparty {
class AkariButton{
 Game& game;
 const void* logic=nullptr;
 bool applied=false;
public:
 bool visible=false,chosen=false;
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
  if(!chosen||applied||!s.power)return;
  // Akari stands on Bjorn's tile. Another power means the player changed their mind.
  if(s.power==SuperGuide&&game.enable(Ability::LunarEcho,s.logic))applied=true;
  else chosen=false;
 }
 void press(){
  if(!visible)return;
  chosen=!chosen;
  if(chosen)game.clickTile(find("akari")->nightsTile);
 }
};
}
