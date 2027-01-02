#pragma once
// The round state machine. It has no Windows or game code, so it can be tested alone.
#include "protocol.hpp"
#include "characters.hpp"
namespace pinparty {
// Board states from Haggle's LogicMgr::State.
enum BoardState{LevelDone=5,InitLevel=8,CharacterDialog=9};

struct Snapshot{            // one reading of the game
 bool atMenu=false;
 const void* board=nullptr;
 const void* logic=nullptr;
 int mode=-1,stage=-1,slot=-1,state=-1,power=0,score=-1;
 bool duel=false;
 const Character* custom=nullptr; // the custom ability now switched on
};
struct Game{
 virtual ~Game()=default;
 virtual bool nights()const=0;
 virtual bool scoreIsExperimental()const=0;
 virtual Snapshot read()=0;
 virtual void openBoard(int stage,int slot)=0;
 virtual void clickTile(int tile)=0;
 virtual void clickPlay()=0;
 virtual bool enable(const Character&,const void* logic)=0; // false if it cannot be loaded
 virtual void disable()=0;
};

constexpr int QUICK_PLAY=2,DELUXE_STAGES=11,NIGHTS_STAGES=12;

class Round{
 Game& game;
 const Character* hero=nullptr;
 const void *board=nullptr,*logic=nullptr;
 uint32_t since=0,stable=0,changed=0;
 int wantStage=-1,wantSlot=-1,candidate=-1,repeats=0;
 // Keep one completed Quick Play result across the lobby's idle interval.
 // Any screen change permanently invalidates the shortcut for this board.
 Snapshot result{};
 uint32_t resultRound=0;
 bool sameResult(const Snapshot& s)const{
  return result.board&&s.board==result.board&&s.logic==result.logic&&s.mode==QUICK_PLAY&&
    !s.duel&&s.state==LevelDone&&s.stage==result.stage&&s.slot==result.slot&&s.score==result.score;
 }
 bool pressed=false,ended=false,manual=false,fixedMap=false;
public:
 uint32_t id=0;
 Phase phase=Phase::Idle;
 Error error=Error::None;
 uint32_t flags=0;
 int score=-1,seenStage=-1,seenSlot=-1,power=0;
 explicit Round(Game& g):game(g){}

 bool active()const{return phase!=Phase::Idle&&phase!=Phase::Failed&&phase!=Phase::Finished;}
 bool automatic()const{return active()&&!manual;} // it picks the map and character itself
 void stop(){release();id=0;phase=Phase::Idle;error=Error::None;}
 void fail(Error e){result={};release();phase=Phase::Failed;error=e;}

 void start(uint32_t round,Edition edition,int stage,int slot,const char* character,uint32_t now,bool byHand=false){
  if(!byHand)game.disable();else release();
  if(byHand||stage<0||round==resultRound)result={};
  manual=byHand;
  id=round;error=Error::None;flags=0;score=candidate=-1;repeats=0;
  board=logic=nullptr;seenStage=seenSlot=-1;power=0;pressed=ended=false;
  wantStage=stage;wantSlot=slot;fixedMap=stage>=0;hero=find(character);
  enter(manual||stage<0?Phase::ChooseMap:Phase::Menu,now);stable=0;
  if(edition!=(game.nights()?Edition::Nights:Edition::Deluxe))return fail(Error::WrongGame);
  if(!hero)return fail(Error::UnknownCharacter);
  if(tile()<0)return fail(Error::CharacterUnavailable);
  // The desktop resolves the single bundled pack locally, never from lobby coordinates.
  const bool shrine=!manual&&game.nights()&&stage==NIGHTS_STAGES&&slot==0;
  if(stage>=0&&((stage>=stages()&&!shrine)||slot<0||slot>4))return fail(Error::MapUnavailable);
 }

 void tick(uint32_t now){
  if(result.board&&!sameResult(game.read()))result={};
  if(!active())return;
  Snapshot s=game.read();
  if(s.board){seenStage=s.stage;seenSlot=s.slot;}
  // A paired app may first see the requested board after the picker closed.
  // Only take over scoring at a verified fresh zero, never interrupt play.
  if((phase==Phase::Menu||phase==Phase::ChooseMap||phase==Phase::Loading)&&
     fixedMap&&s.board&&s.logic&&!s.duel&&s.state==1&&mapMatches(s)&&s.score==0&&
     (hero->custom()?s.custom==hero:!s.custom&&(s.power==0||powerMatches(*hero,s.power)))){
   manual=true;flags|=CONFIRMED_MAP;board=s.board;logic=s.logic;
   enter(Phase::Verifying,now);return verify(s,now);
  }
  switch(phase){
   case Phase::Menu:
    if(now-since>180000)return fail(Error::MenuTimeout);
    // Players may already have opened the requested Quick Play board.
    // Claim only a matching character picker, never a running game.
    if(s.board&&s.logic&&!s.duel&&s.state==CharacterDialog&&mapMatches(s)){
     flags|=CONFIRMED_MAP;
     return claim(s,now);
    }
    if(!sameResult(s)&&(s.board||!s.atMenu)){stable=0;return;}
    if(!stable){stable=now?now:1;return;}
    if(now-stable<3000)return;
    // A new assignment is only issued after the lobby locks scores and all
    // players ready again. Consume the shortcut before opening the next board.
    result={};
    enter(Phase::Loading,now);
    return game.openBoard(wantStage,wantSlot);
   case Phase::ChooseMap:
    // No time limit: the player is browsing the game's own menus.
    if(!s.board||s.mode!=QUICK_PLAY||s.state!=CharacterDialog)return;
    if(s.duel)return;
    if(wantStage<0){if(s.stage>=0&&s.stage<stages())return;} // a built-in map is not the custom one
    else if(s.stage!=wantStage||s.slot!=wantSlot)return;
    else flags|=CONFIRMED_MAP;
    error=Error::None;
    return claim(s,now);
   case Phase::Loading:
    if(now-since>30000)return fail(Error::MapUnavailable);
    if(!s.board||s.state!=CharacterDialog)return;
    if(s.duel||!mapMatches(s))return fail(Error::WrongMap);
    flags|=CONFIRMED_MAP;
    return claim(s,now);
   default:break;
  }
  // Leaving mid-bonus cannot prove that the last subtotal was final.
  if(ended&&(s.board!=board||s.logic!=logic||s.state!=LevelDone))return fail(Error::ScoreUnavailable);
  // Before scoring starts, a player choosing by hand may back out and try again.
  if(manual&&phase!=Phase::Playing&&(s.board!=board||s.logic!=logic||!mapMatches(s)||s.duel||
   (phase==Phase::Verifying&&s.state==CharacterDialog)))return again(Error::None,now);
  if(!s.board)return fail(Error::BoardClosed);
  if(s.board!=board||s.logic!=logic)return fail(Error::Restarted);
  if(!mapMatches(s)||s.duel)return fail(Error::WrongMap);
  if(phase==Phase::Choosing)return choose(s,now);
  if(phase==Phase::Verifying)return verify(s,now);
  play(s,now);
 }
private:
 int stages()const{return game.nights()?NIGHTS_STAGES:DELUXE_STAGES;}
 int tile()const{return game.nights()?hero->nightsTile:hero->deluxeTile;}
 bool mapMatches(const Snapshot& s)const{return s.mode==QUICK_PLAY&&s.stage==wantStage&&s.slot==wantSlot;}
 void enter(Phase p,uint32_t now){phase=p;since=now;}
 // By hand, the select screen owns the ability, and it outlives a failed round.
 void release(){if(automatic())game.disable();}
 void again(Error why,uint32_t now){
  error=why;flags=0;score=candidate=-1;repeats=0;
  if(!fixedMap)wantStage=wantSlot=-1;
  enter(Phase::ChooseMap,now);
 }
 void claim(const Snapshot& s,uint32_t now){
  board=s.board;logic=s.logic;wantStage=s.stage;wantSlot=s.slot;
  enter(Phase::Choosing,now);
 }
 void choose(const Snapshot& s,uint32_t now){
  if(manual){ // no time limit: the player is choosing
   if(s.state!=CharacterDialog)enter(Phase::Verifying,now);
   return;
  }
  if(s.state!=CharacterDialog)return pressed?enter(Phase::Verifying,now):fail(Error::CharacterMismatch);
  if(!pressed){
   if(now-since<1100)return; // let the picker finish opening
   game.clickTile(tile());pressed=true;stable=now;return;
  }
  if(stable&&now-stable>=550){stable=0;return game.clickPlay();}
  if(now-since>9000)fail(Error::PickerTimeout);
 }
 void verify(const Snapshot& s,uint32_t now){
  power=s.power;
  // A custom ability replaces whichever original character is underneath.
  bool custom=hero->custom();
  bool matches=custom?!manual||s.custom==hero:!s.custom&&powerMatches(*hero,power);
  if(!matches&&(power!=0||custom||s.custom)&&now-since>1500)
   return manual?again(Error::CharacterMismatch,now):fail(Error::CharacterMismatch);
  if(!sample(s.score,now)&&score<0){
   if(now-since>12000)fail(Error::ScoreUnavailable);
   return;
  }
  // Power 0 means this edition cannot be read back. Report that, don't guess.
  if(!matches&&now-since<=6000)return;
  if(custom&&!manual&&!game.enable(*hero,logic))
   return fail(Error::CharacterUnavailable);
  if(matches)flags|=CONFIRMED_CHARACTER;
  if(game.scoreIsExperimental())flags|=EXPERIMENTAL_SCORE;
  changed=now;enter(Phase::Playing,now);
 }
 void play(const Snapshot& s,uint32_t now){
  if(s.score==0&&score>0&&s.state!=LevelDone)return fail(Error::Restarted);
  if(!ended&&s.state==LevelDone){changed=now;flags|=COUNTING_BONUSES;}
  // Even one changed or unreadable sample interrupts the settling interval.
  if(s.score!=score||s.score<0)changed=now;
  if(sample(s.score,now))changed=now;
  if(s.state!=LevelDone){changed=now;return;}
  // Bonuses are still being added when the level ends. Wait for the total to settle.
  ended=true;
  if(now-changed>=6000&&repeats>=3&&s.score==score&&score>=0){
   flags&=~COUNTING_BONUSES;
   if(!manual&&s.score==score&&score>=0&&s.board&&s.logic&&!s.duel){
    result=s;resultRound=id;
   }
   finish(now);
  }
 }
 void finish(uint32_t now){release();enter(Phase::Finished,now);}
 // Accept a value after three equal readings. The first must be a fresh zero.
 bool sample(int value,uint32_t){
  if(value<0||value>999999999||(score<0&&value!=0)||value<score){repeats=0;candidate=-1;return false;}
  if(value!=candidate){candidate=value;repeats=0;}
  if(++repeats<3||value==score)return false;
  score=value;return true;
 }
};
}
