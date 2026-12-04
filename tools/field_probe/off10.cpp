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
#include <HouseTypeClass.h>
#include <SuperClass.h>
#include <SuperWeaponTypeClass.h>
#include <FactoryClass.h>
#include <SessionClass.h>
#include <MapClass.h>
#include <TacticalClass.h>
#define P(T,f) printf("%-22s %-26s 0x%04X size=%u\n", #T, #f, (unsigned)offsetof(T,f), (unsigned)sizeof(((T*)0)->f))
int main(){
  P(ObjectClass, Health); P(ObjectClass, IsOnMap); P(ObjectClass, InLimbo);
  P(ObjectClass, IsAlive); P(ObjectClass, Location); P(ObjectClass, IsSelected);
  P(TechnoClass, Owner); P(TechnoClass, CurrentRanking); P(TechnoClass, Veterancy);
  P(TechnoClass, Ammo); P(TechnoClass, CloakState); P(TechnoClass, IsPrimaryFactory);
  P(FootClass, IsFiring); P(FootClass, Destination); P(FootClass, Team);
  P(UnitClass, Type); P(InfantryClass, Type); P(UnitClass, IsHarvesting); P(UnitClass, Deployed);
  P(AircraftClass, Type); P(BuildingClass, Type);
  P(BuildingClass, HasPower); P(BuildingClass, BeingProduced); P(BuildingClass, IsBeingRepaired);
  P(BuildingClass, FiringSWType);
  P(TechnoTypeClass, ID); P(TechnoTypeClass, Strength); P(TechnoTypeClass, Cost); P(TechnoTypeClass, Category);
  P(HouseTypeClass, ID); P(HouseTypeClass, ParentCountry); P(HouseTypeClass, SideIndex);
  P(SuperClass, CustomChargeTime); P(SuperClass, Type); P(SuperClass, Owner);
  P(SuperClass, RechargeTimer); P(SuperClass, IsPresent); P(SuperClass, IsOneTime);
  P(SuperClass, IsReady); P(SuperClass, IsSuspended); P(SuperClass, ReadyFrame);
  P(SuperClass, ChargeDrainState);
  P(SuperWeaponTypeClass, RechargeTime); P(SuperWeaponTypeClass, UseChargeDrain); P(SuperWeaponTypeClass, IsPowered);
  P(FactoryClass, Production); P(FactoryClass, QueuedObjects); P(FactoryClass, Object);
  P(FactoryClass, Owner); P(FactoryClass, IsSuspended);
  P(MapClass, ValidMapCellCount); P(MapClass, MapRect);
  P(TacticalClass, TacticalPos); P(TacticalClass, ZoomInFactor); P(TacticalClass, VisibleCellCount); P(TacticalClass, ContainingMapCoords);
  printf("sizeof SuperClass=0x%X SuperWeaponTypeClass=0x%X FactoryClass=0x%X ObjectClass=0x%X TechnoClass=0x%X\n",
    (unsigned)sizeof(SuperClass),(unsigned)sizeof(SuperWeaponTypeClass),(unsigned)sizeof(FactoryClass),(unsigned)sizeof(ObjectClass),(unsigned)sizeof(TechnoClass));
  return 0;
}
