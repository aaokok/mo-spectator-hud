#define NOMINMAX
#define WIN32_LEAN_AND_MEAN
#include <windows.h>
#include <cstdio>
#include <cstddef>
typedef unsigned char byte;
#include <ObjectClass.h>
#include <TechnoClass.h>
#include <UnitClass.h>
#include <InfantryClass.h>
#include <AircraftClass.h>
#include <BuildingClass.h>
#include <TechnoTypeClass.h>
#define P(T,f) printf("%-20s %-24s 0x%04X size=%u\n", #T, #f, (unsigned)offsetof(T,f), (unsigned)sizeof(((T*)0)->f))
int main(){
  printf("-- ObjectTypeClass --\n");
  P(ObjectTypeClass, ID); P(ObjectTypeClass, Name); P(ObjectTypeClass, Selectable);
  P(ObjectTypeClass, Insignificant); P(ObjectTypeClass, LegalTarget);
  printf("-- TechnoTypeClass --\n");
  P(TechnoTypeClass, Strength); P(TechnoTypeClass, Category); P(TechnoTypeClass, Cost);
  P(TechnoTypeClass, DontScore); P(TechnoTypeClass, Spawned); P(TechnoTypeClass, Spawns);
  P(TechnoTypeClass, SpawnsNumber); P(TechnoTypeClass, MissileSpawn);
  printf("-- TechnoClass (object) --\n");
  P(TechnoClass, Passengers); P(TechnoClass, Transporter); P(TechnoClass, SpawnManager);
  P(TechnoClass, SpawnOwner); P(TechnoClass, Owner);
  P(TechnoClass, MindControlledByHouse); P(TechnoClass, OriginallyOwnedByHouse);
  printf("sizeof TechnoTypeClass=0x%X ObjectTypeClass=0x%X TechnoClass=0x%X\n",
    (unsigned)sizeof(TechnoTypeClass),(unsigned)sizeof(ObjectTypeClass),(unsigned)sizeof(TechnoClass));
  return 0;
}
