#pragma once
// Memory shared by PinParty.exe and the bridge. src/PinParty.Match/BridgeLink.cs
// mirrors this layout. Change VERSION whenever a field moves.
#include <cstdint>
namespace pinparty {
constexpr uint32_t MAGIC=0x31425050; // "PPB1"
constexpr uint32_t VERSION=5;

enum class Phase:uint32_t{Idle,Menu,ChooseMap,Loading,Choosing,Verifying,Playing,Finished,Failed};
enum class Error:uint32_t{
 None,UnsupportedGame,WrongGame,UnknownCharacter,CharacterUnavailable,CharacterMismatch,
 MapUnavailable,WrongMap,MenuTimeout,PickerTimeout,Restarted,BoardClosed,ScoreUnavailable,Fault
};
enum class Edition:uint32_t{Unknown,Deluxe,Nights};
constexpr uint32_t CONFIRMED_MAP=1, CONFIRMED_CHARACTER=2, EXPERIMENTAL_SCORE=4, COUNTING_BONUSES=8;

#pragma pack(push,4)
struct Command{          // written by PinParty.exe
 uint32_t sequence;      // odd while being written
 uint32_t round;         // 0 stops the current round
 uint32_t edition;
 int32_t stage,slot;     // -1: the player opens the map by hand
 char character[24];
 uint32_t manual;        // 1: the player picks the map and character, the bridge only watches
};
struct Status{           // written by the bridge
 uint32_t sequence;      // odd while being written
 uint32_t round;
 uint32_t phase,error,flags;
 int32_t score;          // -1 until a fresh zero has been seen
 int32_t stage,slot,power;
};
struct Fault{            // the latest memory error inside the game, whoever caused it
 uint32_t count,at,access,target; // access: 0 read, 1 write, 8 execute
 uint32_t registers[9];  // eax ebx ecx edx esi edi ebp esp flags
 uint32_t stack[16],code[8];
};
struct Shared{
 uint32_t magic,version;
 uint32_t companionBeat; // PinParty.exe increments this while it is running
 uint32_t edition;       // set by the bridge once it has recognised the game
 uint32_t bridgeBeat;
 Command command;
 Status status;
 // Counters for the test tool. They only ever rise.
 uint32_t buttonShown,chosen,active,greens,minis,dropped,customFailed,miniFailed;
 int32_t boardState,basePower,clickX,clickY; // latest readings, for the same tool
 Fault fault;
 uint32_t code[4][12]; // first bytes of DoPowerup, BeginTurn2, the destructor and ActivatePowerup
};
#pragma pack(pop)
static_assert(sizeof(Command)==48&&sizeof(Status)==36&&sizeof(Fault)==148&&sizeof(Shared)==492);
}
