#pragma once
// Every selectable character. Ids are permanent and shared with the website.
#include <cstring>
namespace pinparty {
// Green-peg power ids from PeggleCommunity/haggle, SexyNights/LogicMgr.hpp.
enum Power{NoPower,SuperGuide,Flippers,Multiball,Pyramid,SpaceBlast,SpookyBall,ZenShot,
 ShotExtender,FlowerPower,Nudge,TimeBomb,FireBall,LuckySpin,
 Electrobolt=-14}; // Haggle does not name Marina's id. Negative: any id of 14 or more.
enum class Ability{Native,MiniAkari};
struct Character{
 const char* id;
 int deluxeTile,nightsTile; // position in the game's own picker, -1 if absent
 int power;                 // power the game reports once this tile is chosen
 Ability ability;
 const wchar_t* name=nullptr; // custom characters only: the name on the banner
 int art=0;                   // their 96 by 96 button in bridge.rc
 int portrait=0;              // their 240 by 240 picture during play
 int label=0;                 // and the 360 by 138 name of their power above it
 bool custom()const{return ability!=Ability::Native;}
};
constexpr Character CHARACTERS[]={
 {"bjorn",0,0,SuperGuide,Ability::Native},
 {"jimmy",1,1,Multiball,Ability::Native},
 {"kat",2,3,Pyramid,Ability::Native},
 {"splork",3,4,SpaceBlast,Ability::Native},
 {"claude",4,5,Flippers,Ability::Native},
 {"renfield",5,2,SpookyBall,Ability::Native},
 {"tula",6,6,FlowerPower,Ability::Native},
 {"warren",7,8,LuckySpin,Ability::Native},
 {"cinderbottom",8,7,FireBall,Ability::Native},
 {"hu",9,9,ZenShot,Ability::Native},
 {"marina",-1,10,Electrobolt,Ability::Native},
 // Custom characters press Bjorn's tile, which every profile has, so that the game
 // has a character to draw. Their ability works whichever original is underneath.
 {"akari",-1,0,SuperGuide,Ability::MiniAkari,L"AKARI",101,201,202},
#ifdef PINPARTY_SAMPLE // a second one, to test the select screen with several
 {"sample",-1,0,SuperGuide,Ability::MiniAkari,L"SAMPLE",101,201,202},
#endif
};
inline const Character* find(const char* id){
 for(auto& c:CHARACTERS)if(!std::strcmp(c.id,id))return &c;
 return nullptr;
}
inline bool powerMatches(const Character& c,int seen){
 return c.power<0?seen>=-c.power&&seen<64:seen==c.power;
}
}
