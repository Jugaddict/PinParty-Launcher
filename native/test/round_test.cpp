// Tests the round rules with a scripted game. No Windows or Peggle needed.
#include "round.hpp"
#include "picker.hpp"
#include "mini_akari.hpp"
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
 bool enable(const Character& c,const void* l)override{if(abilityLoads){akari=l;s.custom=&c;}return abilityLoads;}
 void disable()override{akari=nullptr;s.custom=nullptr;}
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
 {T t;t.picker(1,2);t.g.s.state=1;t.g.s.power=Pyramid;
  t.r.start(42,Edition::Nights,1,2,"kat",t.now);t.run(500);
  CHECK(t.r.phase==Phase::Playing&&t.r.score==0&&t.g.plays==0);
  t.g.s.score=510;t.run(400);CHECK(t.r.score==510);
  t.g.s.state=LevelDone;t.run(5800);CHECK(t.r.flags&COUNTING_BONUSES);
  t.g.s.score=750;t.run(400);CHECK(t.r.phase==Phase::Playing&&t.r.score==750);
  t.g.s.score=-1;t.run(8000);CHECK(t.r.phase==Phase::Playing);
  t.g.s.score=930;t.run(5800);CHECK(t.r.phase==Phase::Playing);
  t.run(900);CHECK(t.r.phase==Phase::Finished&&t.r.score==930&&!(t.r.flags&COUNTING_BONUSES));}
 {T t;t.picker(0,0);t.g.s.state=1;t.g.s.score=100;t.r.start(1,Edition::Nights,0,0,"kat",t.now);
  t.run(5000);CHECK(t.r.phase==Phase::Menu&&t.g.plays==0&&t.r.score<0);}
 std::puts("PASS fresh board detection, late bonus, unreadable total and final lock");
 {T t;t.picker(1,1);t.r.start(9,Edition::Nights,1,2,"kat",t.now);
  t.run(4200);CHECK(t.g.opened==-1&&t.g.tile==-1);
  t.picker(1,2);t.g.s.duel=true;t.run(4200);CHECK(t.g.tile==-1);
  t.g.s.duel=false;t.run(2500);CHECK(t.g.opened==-1&&t.g.tile==3&&t.g.plays==1);}
 std::puts("PASS matching picker auto-selection and wrong-board protection");
 for(int variant=0;variant<8;++variant){
  T t;t.g.n=variant!=1;
  t.toPlay("kat",Pyramid);
  CHECK(t.r.phase==Phase::Playing);
  t.g.s.score=700;t.g.s.state=LevelDone;t.run(7000);
  CHECK(t.r.phase==Phase::Finished&&t.r.score==700);
  t.r.stop();t.g.opened=-1;t.run(9000);CHECK(t.g.opened==-1);
  if(variant==2)t.g.s.duel=true;
  if(variant==3)t.g.s.state=1;
  if(variant==4)t.g.s.score=701;
  if(variant==5)t.g.s.slot=4;
  t.run(300);
  t.r.start(variant==6?7:8,t.g.n?Edition::Nights:Edition::Deluxe,0,1,"bjorn",t.now,variant==7);
  t.run(2900);CHECK(t.g.opened==-1);
  t.run(900);
  if(variant>=2){CHECK(t.g.opened==-1);continue;}
  CHECK(t.g.opened==1&&t.r.phase==Phase::Loading);
  t.picker(0,1);t.run(2300);
  CHECK(t.g.tile==0&&t.g.plays==2);
  t.g.s.state=1;t.g.s.power=SuperGuide;t.run(1200);
  CHECK(t.r.phase==Phase::Playing&&t.r.score==0);
 }
 std::puts("PASS finished board handoff, changed character, stale and active board protection");
 for(int editionIndex=0;editionIndex<2;++editionIndex){
  const bool nights=editionIndex!=0;T t;t.g.n=nights;
  const int count=nights?12:11;
  for(int i=0;i<count*5+(nights?1:0);++i){
   t.g.s={};t.g.s.atMenu=true;t.g.opened=-1;
   t.r.start(i+1,nights?Edition::Nights:Edition::Deluxe,i/5,i%5,"kat",t.now);
   t.run(2500);CHECK(t.g.opened==-1);
   t.run(1000);CHECK(t.g.opened==i);
   t.picker(i/5,i%5);t.run(300);CHECK(t.r.flags&CONFIRMED_MAP);
   t.r.stop();
  }
 }
 {T t;t.r.start(1,Edition::Nights,12,1,"kat",0);CHECK(t.r.error==Error::MapUnavailable);}
 std::puts("PASS automatic menu routing for 115 standard boards and Moonfall");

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
  CHECK(t.r.phase==Phase::Failed&&t.r.error==Error::ScoreUnavailable&&t.r.score==700&&!t.g.akari);}
 {T t;t.toPlay("kat",Pyramid);t.g.s.stage=4;t.run(100);CHECK(t.r.error==Error::WrongMap);}
 {T t;t.toPlay("kat",Pyramid);t.g.s={};t.run(100);CHECK(t.r.error==Error::BoardClosed);}
 {T t;t.g.s.score=400;t.r.start(1,Edition::Nights,0,0,"bjorn",t.now);t.run(3500);t.picker(0,1);t.run(100);CHECK(t.r.error==Error::WrongMap);}
 {T t;t.r.start(1,Edition::Nights,0,0,"bjorn",t.now);t.run(3500);t.picker(0,0);t.g.s.score=400;t.run(2500);t.g.s.state=1;t.g.s.power=1;t.run(13000);CHECK(t.r.error==Error::ScoreUnavailable);}
 {T t;MiniAkari e;int a,b;CHECK(e.enter(&a,0,true)==0&&!e.leave());e.select(&a,7);
  CHECK(e.enter(&a,5,true)==5&&!e.leave()&&e.enter(&b,0,true)==0&&!e.leave()&&e.enter(&a,0,false)==0&&!e.leave());
  CHECK(e.enter(&a,0,true)==3&&e.enter(&a,0,true)==0&&!e.leave()&&e.leave()&&!e.leave()); // the game may call itself inside
  CHECK(e.enter(&a,0,true)==3&&e.leave());
  for(int i=0;i<200;i++){auto d=e.drop();CHECK(d.x>=70&&d.x<=580&&d.y-MiniAkari::RADIUS>0&&d.vx*(325-d.x)>=0&&d.vy>0);}
  e.add(&b,4);CHECK(e.is(&b,4)&&!e.is(&b,5)&&!e.is(&a,4)&&!e.is(nullptr,0));
  CHECK(!e.stuck(&b,4,100,100,0)&&!e.stuck(&b,4,102,100,199)&&!e.stuck(&a,4,100,100,900)); // another ball never shrinks
  CHECK(!e.stuck(&b,4,110,100,210)&&!e.stuck(&b,4,110,101,409)&&e.stuck(&b,4,110,101,410)&&!e.stuck(&b,4,110,101,2000));
  e.clear();CHECK(!e.is(&b,4)&&e.enter(&a,0,true)==0);}
 {T t;CustomPicker b(t.g);const Character &akari=*find("akari"),&other=*find("sample");
  auto go=[&](int state,int power){t.g.s.state=state;t.g.s.power=power;b.tick(t.g.s,true);};
  b.press(akari);CHECK(!b.chosen);t.picker(2,3);go(9,0);CHECK(b.visible);b.press(akari);CHECK(b.chosen&&t.g.tile==0);
  b.press(akari);b.pickerClicked(474,536);go(9,0);CHECK(b.chosen==&akari); // repeated clicks and Play keep her
  b.press(*find("kat"));CHECK(b.chosen==&akari);b.press(other);CHECK(b.chosen==&other);
  go(8,Pyramid);CHECK(!b.visible&&t.g.akari==&t.logic&&t.g.s.custom==&other); // any original underneath
  go(9,0);CHECK(!t.g.akari&&!b.chosen);b.press(akari);b.pickerClicked(260,231);CHECK(!b.chosen);go(1,Pyramid);CHECK(!t.g.akari);
  t.g.abilityLoads=false;go(9,0);b.press(akari);go(1,1);CHECK(b.failed==&akari&&!b.chosen);go(9,0);b.press(akari);CHECK(!b.failed);
  t.g.abilityLoads=true;go(1,1);CHECK(t.g.akari);b.tick(t.g.s,false);CHECK(!b.visible&&!t.g.akari);t.g.n=false;go(9,0);CHECK(!b.visible);
  Place a=customPlace(0),c=customPlace(1),d=customPlace(MAX_CUSTOM-1);CHECK(a.x==332&&a.y==519&&c.x==188&&c.y==519&&d.y==159);}
 // By hand: the player opens the map and chooses, with no time limit. Nothing is clicked for them.
 {T t;CustomPicker b(t.g);auto run=[&](int ms){for(int i=0;i<ms;i+=100){b.tick(t.g.s,true);t.run(100);}};
  auto begin=[&](const char* who,int stage=2){t.r.start(9,Edition::Nights,stage,stage<0?-1:3,who,t.now,true);};
  begin("akari");run(400000);CHECK(t.r.phase==Phase::ChooseMap&&t.g.opened==-1);
  t.picker(4,1);run(500);CHECK(t.r.phase==Phase::ChooseMap);t.g.s={};run(500);
  t.picker(2,3);run(300000);CHECK(t.r.phase==Phase::Choosing&&t.g.tile==-1&&!t.g.plays&&!t.r.automatic());
  t.g.s={};run(200);CHECK(t.r.phase==Phase::ChooseMap&&t.r.error==Error::None); // backed out
  t.picker(2,3);run(200);t.g.s.state=1;t.g.s.power=SuperGuide;run(2500); // Bjorn instead of Akari
  CHECK(t.r.phase==Phase::ChooseMap&&t.r.error==Error::CharacterMismatch&&t.r.score==-1);
  t.g.s.state=9;t.g.s.power=0;run(200);b.press(*find("sample"));t.g.s.state=1;t.g.s.power=1;run(2500);CHECK(t.r.error==Error::CharacterMismatch);
  t.g.s.state=9;t.g.s.power=0;run(200);b.press(*find("akari"));t.g.s.state=1;run(1000);
  CHECK(t.r.phase==Phase::Playing&&t.r.flags==(CONFIRMED_MAP|CONFIRMED_CHARACTER)&&t.r.score==0&&t.r.error==Error::None);
  t.g.s.score=4000;run(500);CHECK(t.r.score==4000);t.r.stop();CHECK(t.g.akari); // she stays hers to play
  begin("kat");t.g.s.state=9;t.g.s.score=0;t.g.s.power=0;run(200);b.press(*find("akari"));t.g.s.state=1;t.g.s.power=Pyramid;run(2500);
  CHECK(t.r.error==Error::CharacterMismatch); // Kat underneath Akari is not Kat
  t.g.s.state=9;t.g.s.power=0;run(200);t.g.s.state=1;t.g.s.power=Pyramid;run(1000);CHECK(t.r.phase==Phase::Playing);
  t.g.s.state=9;run(100);t.g.s={};run(100);CHECK(t.r.error==Error::BoardClosed);
  begin("kat",-1);t.picker(3,1);run(300);CHECK(t.r.phase==Phase::ChooseMap);t.picker(12,0);run(300);CHECK(t.r.phase==Phase::Choosing);
  t.g.s={};run(200);t.picker(13,2);run(300);CHECK(t.r.phase==Phase::Choosing);}
 std::puts("PASS round rules, characters, custom map, scores, mini Akari, custom characters by hand");
}
