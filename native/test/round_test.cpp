// Tests the round rules with a scripted game. No Windows or Peggle needed.
#include "round.hpp"
#include "akari_button.hpp"
#include "lunar_echo.hpp"
#include <cstdio>
#include <cstdlib>
#include <vector>
using namespace pinparty;
#define CHECK(x) do{if(!(x)){std::printf("FAIL line %d: %s (phase %d error %d)\n",__LINE__,#x,int(t.r.phase),int(t.r.error));std::exit(1);}}while(0)
struct Fake:Game{
 bool n=true,abilityLoads=true;int opened=-1,tile=-1,plays=0;Snapshot s;const void* akari=nullptr;
 bool nights()const override{return n;}
 bool scoreIsExperimental()const override{return !n;}
 Snapshot read()override{return s;}
 void openBoard(int a,int b)override{opened=a*5+b;}
 void clickTile(int t)override{tile=t;}
 void clickPlay()override{plays++;}
 bool enable(Ability,const void* l)override{if(abilityLoads)akari=l;return abilityLoads;}
 void disable()override{akari=nullptr;}
};
struct T{
 Fake g;Round r{g};uint32_t now=1000;int board=0,logic=0;
 T(){g.s.atMenu=true;}
 void run(int ms){for(int i=0;i<ms;i+=100){now+=100;r.tick(now);}}
 void picker(int stage,int slot){g.s={false,&board,&logic,2,stage,slot,CharacterDialog,0,0,false};}
 void toPlay(const char* who,int power,int stage=2,int slot=3){
  r.start(7,g.n?Edition::Nights:Edition::Deluxe,stage,slot,who,now);
  run(3500);picker(stage,slot);run(2500);g.s.state=1;g.s.power=power;run(1000);
 }
};
int main(){
 {T t;t.toPlay("kat",Pyramid);
  CHECK(t.g.opened==13&&t.g.tile==3&&t.g.plays==1&&t.r.phase==Phase::Playing);
  CHECK(t.r.flags==(CONFIRMED_MAP|CONFIRMED_CHARACTER)&&t.r.score==0&&!t.g.akari);
  t.g.s.score=5000;t.run(200);CHECK(t.r.score==0);t.run(300);CHECK(t.r.score==5000);
  t.g.s.score=-1;t.run(1000);CHECK(t.r.score==5000);
  t.g.s.score=60000;t.g.s.state=LevelDone;t.run(2000);t.g.s.score=110000;t.run(2000);
  CHECK(t.r.phase==Phase::Playing&&t.r.score==110000);
  t.run(5000);CHECK(t.r.phase==Phase::Finished);
  t.g.s={};t.run(500);CHECK(t.r.phase==Phase::Finished&&t.r.score==110000);
  t.r.start(8,Edition::Nights,0,0,"bjorn",t.now);CHECK(t.r.score==-1&&t.r.phase==Phase::Menu);}
 {T t;t.toPlay("kat",SuperGuide);t.run(1500);CHECK(t.r.error==Error::CharacterMismatch);}
 {T t;t.toPlay("marina",14);CHECK(t.r.phase==Phase::Playing&&t.g.tile==10);}
 {T t;t.toPlay("akari",SuperGuide);CHECK(t.r.phase==Phase::Playing&&t.g.akari==&t.logic);
  t.r.stop();CHECK(!t.g.akari);}
 {T t;t.g.abilityLoads=false;t.toPlay("akari",SuperGuide);CHECK(t.r.error==Error::CharacterUnavailable);}
 {T t;t.toPlay("akari",Pyramid);CHECK(t.r.phase==Phase::Playing&&t.r.flags==(CONFIRMED_MAP|CONFIRMED_CHARACTER)&&t.g.akari);}
 {T t;t.g.n=false;t.toPlay("hu",0);t.run(7000);
  CHECK(t.r.phase==Phase::Playing&&t.r.flags==(CONFIRMED_MAP|EXPERIMENTAL_SCORE));}
 {T t;t.g.n=false;t.r.start(1,Edition::Deluxe,0,0,"akari",0);CHECK(t.r.error==Error::CharacterUnavailable);
  t.r.start(2,Edition::Nights,0,0,"hu",0);CHECK(t.r.error==Error::WrongGame);
  t.r.start(3,Edition::Deluxe,11,0,"hu",0);CHECK(t.r.error==Error::MapUnavailable);
  t.r.start(4,Edition::Deluxe,0,0,"nobody",0);CHECK(t.r.error==Error::UnknownCharacter);}
 {T t;t.r.start(1,Edition::Nights,-1,-1,"akari",t.now);t.run(200000);CHECK(t.r.phase==Phase::ChooseMap);
  t.picker(3,1);t.run(2000);CHECK(t.r.phase==Phase::ChooseMap&&t.g.tile==-1);
  t.picker(12,0);t.run(2500);t.g.s.state=1;t.g.s.power=SuperGuide;t.run(1000);
  CHECK(t.r.phase==Phase::Playing&&t.r.flags==CONFIRMED_CHARACTER);}
 {T t;t.toPlay("kat",Pyramid);t.g.s.score=900;t.run(500);t.g.s.score=0;t.run(100);CHECK(t.r.error==Error::Restarted&&t.r.score==900);}
 {T t;t.toPlay("akari",SuperGuide);t.g.s.score=700;t.g.s.state=LevelDone;t.run(1000);t.g.s.state=InitLevel;t.g.s.score=0;t.run(100);
  CHECK(t.r.phase==Phase::Finished&&t.r.score==700&&!t.g.akari);}
 {T t;t.toPlay("kat",Pyramid);t.g.s.stage=4;t.run(100);CHECK(t.r.error==Error::WrongMap);}
 {T t;t.toPlay("kat",Pyramid);t.g.s={};t.run(100);CHECK(t.r.error==Error::BoardClosed);}
 {T t;t.g.s.score=400;t.r.start(1,Edition::Nights,0,0,"bjorn",t.now);t.run(3500);t.picker(0,1);t.run(100);CHECK(t.r.error==Error::WrongMap);}
 {T t;t.r.start(1,Edition::Nights,0,0,"bjorn",t.now);t.run(3500);t.picker(0,0);t.g.s.score=400;t.run(2500);t.g.s.state=1;t.g.s.power=1;t.run(13000);CHECK(t.r.error==Error::ScoreUnavailable);}
 {T t;LunarEcho e;int a,b;CHECK(e.green(&a,0,true)==0);e.select(&a);
  CHECK(e.green(&a,5,true)==5&&e.green(&b,0,true)==0&&!e.nextTurn(&a,1));
  CHECK(e.green(&a,0,true)==3&&!e.nextTurn(&a,2)&&e.green(&a,0,true)==3&&!e.nextTurn(&a,3)&&e.nextTurn(&a,1)&&!e.nextTurn(&a,1));
  e.green(&a,0,true);CHECK(!e.nextTurn(&a,1)&&!e.nextTurn(&a,2)&&!e.nextTurn(&a,5)&&!e.nextTurn(&a,1));
  e.green(&a,0,true);CHECK(!e.nextTurn(&b,2)&&!e.nextTurn(&a,2)&&!e.nextTurn(&a,1));}
{T t;AkariButton b(t.g);auto go=[&](int state,int power){t.g.s.state=state;t.g.s.power=power;b.tick(t.g.s,true);};
  b.press();CHECK(!b.chosen);t.picker(2,3);go(9,0);CHECK(b.visible);b.press();CHECK(b.chosen&&t.g.tile==0);
  b.press();b.pickerClicked(474,536);go(9,0);CHECK(b.chosen); // repeated clicks and Play keep her
  go(8,Pyramid);CHECK(!b.visible&&t.g.akari==&t.logic); // any original underneath
  go(9,0);CHECK(!t.g.akari&&!b.chosen);b.press();b.pickerClicked(260,231);CHECK(!b.chosen);go(1,Pyramid);CHECK(!t.g.akari);
  t.g.abilityLoads=false;go(9,0);b.press();go(1,1);CHECK(b.failed&&!b.chosen);
  go(9,0);b.tick(t.g.s,false);CHECK(!b.visible);t.g.n=false;go(9,0);CHECK(!b.visible);}
 std::puts("PASS round rules, characters, custom map, scores, Lunar Echo, Akari button");
}
