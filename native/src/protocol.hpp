#pragma once
// Memory shared by PinParty.exe and the bridge. src/PinParty.Match/BridgeLink.cs
// mirrors this layout. Change VERSION whenever a field moves.
#include <cstdint>
namespace pinparty {
constexpr uint32_t MAGIC=0x31425050; // "PPB1"
constexpr uint32_t VERSION=2;

enum class Phase:uint32_t{Idle,Menu,ChooseMap,Loading,Choosing,Verifying,Playing,Finished,Failed};
enum class Error:uint32_t{
 None,UnsupportedGame,WrongGame,UnknownCharacter,CharacterUnavailable,CharacterMismatch,
 MapUnavailable,WrongMap,MenuTimeout,PickerTimeout,Restarted,BoardClosed,ScoreUnavailable,Fault
};
enum class Edition:uint32_t{Unknown,Deluxe,Nights};
constexpr uint32_t CONFIRMED_MAP=1, CONFIRMED_CHARACTER=2, EXPERIMENTAL_SCORE=4;

#pragma pack(push,4)
struct Command{          // written by PinParty.exe
 uint32_t sequence;      // odd while being written
 uint32_t round;         // 0 stops the current round
 uint32_t edition;
 int32_t stage,slot;     // -1: the player opens the map by hand
 char character[24];
};
struct Status{           // written by the bridge
 uint32_t sequence;      // odd while being written
 uint32_t round;
 uint32_t phase,error,flags;
 int32_t score;          // -1 until a fresh zero has been seen
 int32_t stage,slot,power;
};
struct Shared{
 uint32_t magic,version;
 uint32_t companionBeat; // PinParty.exe increments this while it is running
 uint32_t edition;       // set by the bridge once it has recognised the game
 uint32_t bridgeBeat;
 Command command;
 Status status;
 // Counters for the test tool. They only ever rise.
 uint32_t buttonShown,akariChosen,akariActive,greens,guides;
};
#pragma pack(pop)
static_assert(sizeof(Command)==44&&sizeof(Status)==36&&sizeof(Shared)==120);
}
