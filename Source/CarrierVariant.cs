using System;
using System.Linq;
using System.Collections;
using BepInEx.Logging;
using HarmonyLib;
using Mirage;
using NuclearOption.SavedMission;
using UnityEngine;
using Object=UnityEngine.Object;

namespace Patty5.CarrierCatapultLab {
    // A definition alias to the user's installed stock prefab; never duplicates its asset or network prefab.
    internal static class CarrierVariant {
        internal const string Key=CatapultRules.CarrierKey;
        private static ShipDefinition variant,source;
        private static string label;
        private static ManualLogSource logger;
        private static System.Reflection.FieldInfo editorProviders;
        internal static void Install(string name,ManualLogSource log){
            label=string.IsNullOrWhiteSpace(name)?"Juggernaut Class Carrier":name.Trim();logger=log;
            var harmony=new Harmony("patty5.carrier.catapultlab.variant");
            var book=AccessTools.Method(typeof(Encyclopedia),"AfterLoad",Type.EmptyTypes);
            var editorType=AccessTools.TypeByName("NuclearOption.MissionEditorScripts.Buttons.NewUnitPanel");
            var editor=AccessTools.Method(editorType,"get_UnitDefinitions");
            var editorTab=AccessTools.Method(editorType,"TabClickedUnit");
            editorProviders=AccessTools.Field(editorType,"unitProviders");
            var spawnEditor=AccessTools.Method(typeof(Spawner),"SpawnFromUnitDefinitionInEditor");
            var spawnSaved=AccessTools.Method(typeof(Spawner),"TrySpawnShip");
            var registerUnit=AccessTools.Method(typeof(UnitRegistry),"RegisterUnit",new[]{typeof(Unit),typeof(PersistentID)});
            var reportKilled=AccessTools.Method(typeof(Unit),"ReportKilled",new[]{typeof(KillCause)});
            if(book==null||editor==null||editorTab==null||editorProviders==null||spawnEditor==null||spawnSaved==null)throw new MissingMethodException("Carrier editor hooks not found");
            harmony.Patch(book,postfix:new HarmonyMethod(typeof(CarrierVariant),nameof(Register)));
            harmony.Patch(editor,postfix:new HarmonyMethod(typeof(CarrierVariant),nameof(EditorChoices)));
            harmony.Patch(editorTab,prefix:new HarmonyMethod(typeof(CarrierVariant),nameof(PrepareEditorTab)));
            harmony.Patch(spawnEditor,postfix:new HarmonyMethod(typeof(CarrierVariant),nameof(EditorSpawn)));
            harmony.Patch(spawnSaved,postfix:new HarmonyMethod(typeof(CarrierVariant),nameof(SavedSpawn)));
            if(registerUnit!=null)harmony.Patch(registerUnit,postfix:new HarmonyMethod(typeof(CarrierVariant),nameof(RegisteredUnit)));
            if(reportKilled!=null)harmony.Patch(reportKilled,prefix:new HarmonyMethod(typeof(CarrierVariant),nameof(BeforeReportKilled)));
            logger.LogInfo($"Juggernaut persistent identity hooks: register={registerUnit!=null}, kill report={reportKilled!=null}.");
        }
        private static bool HasSkiJump(ShipDefinition definition){
            if(!definition||!definition.unitPrefab)return false;
            var b=definition.unitPrefab.GetComponentInChildren<Airbase>(true);
            return b&&b.runways!=null&&b.runways.Any(r=>r!=null&&r.Takeoff&&r.SkiJump);
        }
        private static void Register(Encyclopedia __instance){
            try{
                if(!__instance||__instance.ships==null||Encyclopedia.Lookup==null)return;
                if(variant&&source&&__instance.ships.Contains(source)){
                    Encyclopedia.Lookup[Key]=variant;return;
                }
                source=__instance.ships.Where(d=>d&&d.unitPrefab&&d.jsonKey!=Key&&(d.shipType==ShipType.CV||HasSkiJump(d)))
                    .OrderByDescending(HasSkiJump).ThenBy(d=>d.jsonKey,StringComparer.Ordinal).FirstOrDefault();
                if(!source){logger.LogWarning("No aircraft carrier template found; variant not registered.");return;}
                variant=Object.Instantiate(source);
                variant.name=Key;variant.jsonKey=Key;variant.unitName=label;
                variant.description="Patty5 Games Juggernaut Class Carrier. Experimental flat deck, manual catapult hookup and blast deflector.";
                // Keep the same existing network prefab and ID. Single-player use only.
                ((INetworkDefinition)variant).LookupIndex=((INetworkDefinition)source).LookupIndex;
                Encyclopedia.Lookup[Key]=variant;
                // Do not add to ships/IndexLookup: this avoids duplicate prefab registration and shifting network IDs.
                logger.LogInfo($"Editor carrier variant '{label}' ({Key}) uses installed prefab {source.jsonKey}.");
            }catch(Exception e){logger.LogError(e);}
        }
        private static void EditorChoices(ref UnitDefinition[] __result){
            if(__result==null)return;
            if(!variant)Register(Encyclopedia.i);
            if(!variant||!source||!__result.Contains(source)||__result.Contains(variant))return;
            var choices=new UnitDefinition[__result.Length+1];Array.Copy(__result,choices,__result.Length);choices[choices.Length-1]=variant;__result=choices;
        }
        private static void PrepareEditorTab(string __1){
            // Update the editor-only provider arrays before the dropdown is populated, even if its tiny getter is inlined.
            try{
                if(!variant)Register(Encyclopedia.i);
                if(!variant||!(editorProviders.GetValue(null) is IDictionary providers)||!providers.Contains(__1))return;
                var provider=providers[__1];
                foreach(string fieldName in new[]{"noEvent","allowEvent"}){
                    var field=AccessTools.Field(provider.GetType(),fieldName);
                    if(field==null||!(field.GetValue(provider) is UnitDefinition[] choices))continue;
                    var updated=choices;EditorChoices(ref updated);if(updated!=choices)field.SetValue(provider,updated);
                }
            }catch(Exception ex){logger.LogWarning("Editor carrier choice: "+ex.Message);}
        }
        private static void EditorSpawn(UnitDefinition __0,Unit __result){
            if(__0&&__0.jsonKey==Key&&__result is Ship ship)Assign(ship);
        }
        private static void SavedSpawn(SavedShip __0,ref Ship __1,bool __result){
            if(__result&&__0!=null&&__0.type==Key&&__1)Assign(__1);
        }
        internal static bool IsCustom(Ship ship)=>ship&&CatapultRules.IsCustomCarrier(ship.definition?.jsonKey,ship.SavedUnit?.type);
        private static void RegisteredUnit(Unit __0,PersistentID __1){
            if(__0 is Ship ship&&IsCustom(ship))EnsureIdentity(ship,__1);
        }
        private static void BeforeReportKilled(Unit __instance){
            // This is the exact source record MessageManager uses to display the attacker/victim.
            if(__instance is Ship ship&&IsCustom(ship))EnsureIdentity(ship,ship.persistentID);
        }
        internal static void EnsureIdentity(Ship ship){
            if(IsCustom(ship))EnsureIdentity(ship,ship.persistentID);
        }
        private static void EnsureIdentity(Ship ship,PersistentID id){
            if(!variant||!ship)return;
            // Never rename the source definition, never edit a stock Hyperion record,
            // and never substitute an unrelated PersistentID.
            if(ship.definition!=variant)ship.definition=variant;
            if(ship.unitName!=variant.unitName)ship.unitName=variant.unitName;
            if(UnitRegistry.TryGetPersistentUnit(id,out var record)&&record!=null&&ReferenceEquals(record.unit,ship)){
                if(record.unitName!=variant.unitName||record.definition!=variant){
                    string old=record.unitName;record.unitName=variant.unitName;record.definition=variant;
                    logger.LogInfo($"Juggernaut persistent identity synchronized: '{old}' -> '{record.unitName}' (ID {id.Id}).");
                }
            }
        }
        private static void Assign(Ship ship){
            if(!variant||!ship)return;
            // TrySpawnShip and the editor hook provide positive identification via the saved/selected key;
            // registration may already have cached the stock name before this postfix runs.
            EnsureIdentity(ship,ship.persistentID);
            logger.LogInfo($"Identified custom carrier instance: {ship.UniqueName} ({Key}).");
        }
    }
}

