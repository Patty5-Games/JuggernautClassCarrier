using System;
using System.Collections.Generic;
using System.Reflection;
using BepInEx;
using BepInEx.Configuration;
using HarmonyLib;
using UnityEngine;
using UnityEngine.InputSystem;
using Object=UnityEngine.Object;

namespace Patty5.CarrierCatapultLab {
    [BepInPlugin("patty5.carrier.catapultlab","Carrier Catapult Lab","1.0.0")]
    [DefaultExecutionOrder(10000)]
    public sealed class CatapultPlugin : BaseUnityPlugin {
        private sealed class Lane {
            internal Ship Ship;
            internal Airbase Base;
            internal Airbase.Runway Runway;
            internal DeckLaneLayout Layout;
            internal int Number=1;
            internal long Key=>((long)Ship.GetInstanceID())*4+Number;
            internal DeckHardware Hardware;
            internal Vector3 Forward, Side, Start;
            internal float Length, Width; internal bool FlatReady;
            internal bool Refresh(){
                if(!Ship||Ship.disabled||!Base||Base.disabled||Runway==null||!Runway.Start||!Runway.End||!Runway.Takeoff)return false;
                Start=Layout==null?Runway.Start.position:Ship.transform.TransformPoint(Layout.LocalStart);
                var end=Layout==null?Runway.End.position:Ship.transform.TransformPoint(Layout.LocalEnd);
                var dir=Vector3.ProjectOnPlane(end-Start,Ship.transform.up);
                Length=dir.magnitude;Width=Layout==null?Runway.GetWidth():Layout.Width;
                if(!CatapultRules.Finite(Length)||Length<40f||!CatapultRules.Finite(Width)||Width<=0)return false;
                Forward=dir/Length;Side=Vector3.Cross(Ship.transform.up,Forward).normalized;return true;
            }
            internal Vector3 DeckVelocity(Vector3 point)=>Ship.rb?Ship.rb.GetPointVelocity(point):Runway.GetVelocity();
        }
        private struct Frame {
            internal float Along,Cross,Heading,Speed,ForwardSpeed,Height,Throttle,Brake,VerticalSpeed,NoseAlong,Gap,IndicatedSpeed,LateralSpeed,CarrierSpeed,DeckForwardSpeed;
            internal int Contacts;
            internal int KnownGear,ExtendedGear,NativeContacts,ProbeContacts;
            internal bool Gear;
        }
        private ConfigEntry<bool> enabledSetting;
        private ConfigEntry<Key> launchKey;
        private ConfigEntry<bool> hud;
        private ConfigEntry<bool> diagnosticHud;
        private ConfigEntry<bool> shieldEnabled;
        private ConfigEntry<bool> allowStock;
        private ConfigEntry<bool> showSteam;
        private ConfigEntry<bool> detailedArt;
        private ConfigEntry<bool> secondCatapult;
        private bool legacyKeyFailed;
        private string shieldStatus="";
        private FieldInfo attachedBase, controlInputs;
        private readonly DeckContactDetector deckContacts=new DeckContactDetector();
        private readonly List<Lane> lanes=new List<Lane>();
        private readonly Dictionary<long,DeckHardware> installedHardware=new Dictionary<long,DeckHardware>();
        private readonly HashSet<long> presentHardware=new HashSet<long>();
        private readonly List<long> staleHardware=new List<long>();
        private readonly HashSet<int> reported=new HashSet<int>();
        private readonly HashSet<int> presentShips=new HashSet<int>();
        private readonly List<int> staleShips=new List<int>();
        private readonly Dictionary<int,DeckLaneLayout> secondaryLayouts=new Dictionary<int,DeckLaneLayout>();
        private Aircraft aircraft;
        private int lastReportedContactCount=-1; private long lastReportedLane=long.MinValue;
        private Lane nearby, held, active, requestedLane;
        private bool trafficBlocked;
        private float checkTrafficAt;
        private DeckRestraint restraint;
        private readonly Dictionary<int,FlatDeckConversion> flatDecks=new Dictionary<int,FlatDeckConversion>();
        private float scanAt, launchedAt, target, lostContact, noticeUntil, initialNose, initialSpeed, releaseNose, strokeDistance, spool, accelCommand, holdAlong, holdCross, holdHeight, alignUntil, nextStrokeLog;
        private string notice="", status="";
        private Frame displayed;
        private bool requested, visible, ready, valid, aligning;
        private GUIStyle header,detail,hudStatus,hudValue;
        private int noticeLane;

        private void Awake(){
            enabledSetting=Config.Bind("Lab","EnableCatapultLab",true,"Experimental single-player only. Modifies only the custom carrier instance at runtime.");
            launchKey=Config.Bind("Controls","LaunchKey",Key.Insert,"Press to connect; press again to disconnect or abort.");
            var bindingMigrated=Config.Bind("Controls","InsertMigrationComplete",false,"Tracks the one-time migration from the original flight-test F8 binding.");
            if(!bindingMigrated.Value){if(launchKey.Value==Key.F8){launchKey.Value=Key.Insert;Logger.LogInfo("Migrated previous F8 launch binding to Insert.");}bindingMigrated.Value=true;Config.Save();}
            hud=Config.Bind("Display","ShowAlignmentHUD",true,"Display compact catapult status near the carrier.");
            diagnosticHud=Config.Bind("Display","ShowDiagnosticHUD",false,"Expand the compact catapult HUD with wheel-contact, alignment and speed diagnostics.");
            shieldEnabled=Config.Bind("Display","AnimateBlastDeflector",true,"Experimental visual-only deck shield. No collision or damage model.");
            showSteam=Config.Bind("Display","ShowDeckSteam",true,"Visible standby steam and stronger launch steam on the catapult track.");
            detailedArt=Config.Bind("Display","DetailedDeckArt",true,"Original textured launch lane and flush segmented deflector. Set false and restart for proven prototype visuals.");
            secondCatapult=Config.Bind("Carrier","EnableSecondaryCatapult",true,"Enable the staggered CAT 2 on the Juggernaut when deck support and structure clearance are verified.");
            allowStock=Config.Bind("Lab","AllowStockCarrierFlightTest",false,"Optional testing on the stock aircraft carrier. Default: only the custom editor variant has catapult gameplay.");
            var displayName=Config.Bind("Carrier","DisplayName","Juggernaut Class Carrier","Mission-editor label. The saved mission identifier does not change.");
            if(displayName.Value=="Fleet Carrier (Catapult)"){displayName.Value="Juggernaut Class Carrier";Config.Save();}
            attachedBase=AccessTools.Field(typeof(Ship),"attachedAirbase");
            controlInputs=AccessTools.Field(typeof(Aircraft),"controlInputs");
            valid=attachedBase!=null&&controlInputs!=null&&deckContacts.Available;
            if(!valid)Logger.LogError("Incompatible game build: required deck/aircraft fields missing; Catapult Lab disabled.");
            else {
                try{CarrierVariant.Install(displayName.Value,Logger);}catch(Exception ex){Logger.LogError(ex);}
                Logger.LogInfo("Catapult Lab v1.0.0 loaded. Juggernaut dual catapults, persistent carrier identity and compact launch HUD. Connect: "+launchKey.Value+".");
            }
        }
        private bool LocalFlight(out Aircraft jet){
            jet=null;
            return valid&&enabledSetting.Value&&GameManager.gameState==GameState.SinglePlayer&&GameManager.GetLocalAircraft(out jet)
                && !GameManager.GetLocalPilotDismounted(out _) && jet&&!jet.disabled&&jet.LocalSim&&jet.CockpitRB()&&!jet.CockpitRB().isKinematic&&jet.Ignition;
        }
        private bool Allied(Aircraft jet,Lane lane){
            var own=jet.NetworkHQ; var other=lane.Base.CurrentHQ;
            return own&&other&&own==other;
        }
        private void ResetFlight(Aircraft jet){
            ReleaseRestraint(); nearby=null; requestedLane=null; requested=false; visible=false; ready=false;
            notice=""; noticeUntil=0;noticeLane=0;deckContacts.Reset();lastReportedContactCount=-1;lastReportedLane=long.MinValue;
            aircraft=jet;
        }
        private void Scan(){
            lanes.Clear();presentHardware.Clear();presentShips.Clear();
            foreach(var ship in Object.FindObjectsByType<Ship>(FindObjectsSortMode.None)){
                if(!ship||ship.disabled)continue;
                bool custom=CarrierVariant.IsCustom(ship);
                if(custom)CarrierVariant.EnsureIdentity(ship);
                if(!allowStock.Value&&!custom)continue;
                var b=attachedBase.GetValue(ship) as Airbase;
                if(!b)b=ship.GetComponentInChildren<Airbase>(true);
                if(!b||b.disabled||b.runways==null)continue;
                // Select the original runway for CAT 1. CAT 2 is a separate runtime-only deck lane.
                int id=ship.GetInstanceID(); flatDecks.TryGetValue(id,out var flat);
                Lane best=null; bool cv=ship.definition is ShipDefinition sd&&sd.shipType==ShipType.CV;
                foreach(var runway in b.runways){
                    if(runway==null||!runway.Takeoff||(!runway.SkiJump&&!cv)||(flat!=null&&flat.Success&&runway!=flat.Runway))continue;
                    var candidate=new Lane{Ship=ship,Base=b,Runway=runway};
                    if(candidate.Refresh()&&(best==null||(runway.SkiJump&&!best.Runway.SkiJump)||(runway.SkiJump==best.Runway.SkiJump&&candidate.Length>best.Length)))best=candidate;
                }
                if(best==null)continue;
                presentShips.Add(id);
                if(custom&&flat==null){flat=FlatDeckConversion.Apply(ship,best.Runway,Logger);flatDecks[id]=flat;best.Refresh();}
                best.FlatReady=!custom||(flat!=null&&flat.Success);
                InstallLane(best);
                // Custom Juggernaut only: keep CAT 1 and add the staggered CAT 2 if the actual deck fits.
                if(custom&&best.FlatReady&&secondCatapult.Value){
                    if(!secondaryLayouts.TryGetValue(id,out var layout)){
                        string fit;try{layout=DeckLaneLayout.Fit(ship,best.Start,best.Start+best.Forward*best.Length,out fit);}catch(Exception ex){layout=null;fit="layout verification exception: "+ex.Message;}
                        secondaryLayouts[id]=layout;
                        if(layout!=null)Logger.LogInfo("CAT 2 LAYOUT VERIFIED: "+fit);
                        else Logger.LogWarning("CAT 2 DISABLED: "+fit);
                    }
                    if(layout!=null){
                        var second=new Lane{Ship=ship,Base=b,Runway=best.Runway,Layout=layout,Number=2,FlatReady=true};
                        if(second.Refresh())InstallLane(second);
                    }
                }
                if(reported.Add(ship.GetInstanceID())){
                    var start=ship.transform.InverseTransformPoint(best.Runway.Start.position);
                    var end=ship.transform.InverseTransformPoint(best.Runway.End.position);
                    Logger.LogInfo($"Carrier lane: {ship.unitName} ({ship.definition?.jsonKey}), start {start:F2}, end {end:F2}, length {best.Length:F1}, width {best.Width:F1}, ski jump={best.Runway.SkiJump}");
                    foreach(var renderer in ship.GetComponentsInChildren<Renderer>(true)){
                        string name=renderer.name.ToLowerInvariant();if((name.Contains("deck")||name.Contains("ramp")||name.Contains("ski"))&&!name.Contains("cat 1")&&!name.Contains("steam vent"))Logger.LogInfo($"Deck geometry candidate: {renderer.name} at {ship.transform.InverseTransformPoint(renderer.bounds.center):F2}");
                    }
                    foreach(var collider in ship.GetComponentsInChildren<Collider>(true)){
                        string name=collider.name.ToLowerInvariant();if(collider.enabled&&(name.Contains("deck")||name.Contains("ramp")||name.Contains("ski")))Logger.LogInfo($"Deck collider candidate: {collider.name} ({collider.GetType().Name}) at {ship.transform.InverseTransformPoint(collider.bounds.center):F2}");
                    }
                }
            }
            staleHardware.Clear();foreach(var pair in installedHardware)if(!presentHardware.Contains(pair.Key)||!pair.Value.Alive)staleHardware.Add(pair.Key);
            foreach(long key in staleHardware){
                var old=installedHardware[key];
                if((held!=null&&held.Hardware==old)||(active!=null&&active.Hardware==old))StopLaunch("CATAPULT RELEASED - HARDWARE CHANGED");
                old.Dispose();installedHardware.Remove(key);
            }
            staleShips.Clear();foreach(var pair in flatDecks)if(!presentShips.Contains(pair.Key)||!pair.Value.Alive)staleShips.Add(pair.Key);
            foreach(int id in staleShips){flatDecks[id].Dispose();flatDecks.Remove(id);secondaryLayouts.Remove(id);reported.Remove(id);}
        }
        private void InstallLane(Lane lane){
            long key=lane.Key;presentHardware.Add(key);
            if(!installedHardware.TryGetValue(key,out var hardware)||!hardware.Alive){
                if(hardware!=null)hardware.Dispose();
                try{
                    try{hardware=new DeckHardware(lane.Ship,lane.Start,lane.Forward,lane.Length,lane.Width,detailedArt.Value,lane.Number);}
                    catch(Exception artError){
                        if(!detailedArt.Value)throw;
                        Logger.LogWarning($"CAT {lane.Number}: detailed art failed; retaining proven prototype hardware. "+artError.Message);
                        hardware=new DeckHardware(lane.Ship,lane.Start,lane.Forward,lane.Length,lane.Width,false,lane.Number);
                    }
                    installedHardware[key]=hardware;
                    Logger.LogInfo($"Permanent CAT {lane.Number} hardware installed on {lane.Ship.unitName}: detailed art={hardware.DetailedArt}; rail length={hardware.TrackLength:F1}m, deflector={hardware.HasShield}; deck-probe fallbacks={hardware.ProbeFallbacks}.");
                }catch(Exception ex){installedHardware.Remove(key);Logger.LogError($"CAT {lane.Number} deck hardware build failed: "+ex);hardware=null;}
            }
            lane.Hardware=hardware;lanes.Add(lane);
        }
        private Frame Read(Aircraft jet,Lane lane){
            var delta=jet.transform.position-lane.Start;
            var cockpit=jet.CockpitRB();
            var deckVelocity=lane.DeckVelocity(cockpit.worldCenterOfMass);
            var rel=cockpit.linearVelocity-deckVelocity;
            var shipVelocity=lane.Ship.rb?lane.Ship.rb.linearVelocity:lane.Runway.GetVelocity();
            var heading=Vector3.ProjectOnPlane(jet.transform.forward,lane.Ship.transform.up);
            var input=controlInputs.GetValue(jet) as ControlInputs;
            var support=deckContacts.Read(jet,lane.Ship,lane.Start,lane.Forward);
            float along=Vector3.Dot(delta,lane.Forward);
            bool down=jet.gearState==LandingGear.GearState.LockedExtended||
                (jet.gearDeployed&&support.Extended>=2&&jet.gearState!=LandingGear.GearState.Retracting&&jet.gearState!=LandingGear.GearState.LockedRetracted);
            return new Frame{Along=along,Cross=Vector3.Dot(delta,lane.Side),
                Height=Vector3.Dot(delta,lane.Ship.transform.up),Heading=heading.sqrMagnitude<.1f?180:Vector3.Angle(heading,lane.Forward),
                CarrierSpeed=Vector3.ProjectOnPlane(shipVelocity,Vector3.up).magnitude,DeckForwardSpeed=Vector3.Dot(deckVelocity,lane.Forward),
                IndicatedSpeed=jet.speed,Speed=rel.magnitude,ForwardSpeed=Vector3.Dot(rel,lane.Forward),LateralSpeed=Vector3.Dot(rel,lane.Side),VerticalSpeed=Vector3.Dot(rel,lane.Ship.transform.up),Contacts=support.Total,
                KnownGear=support.Known,ExtendedGear=support.Extended,NativeContacts=support.Native,ProbeContacts=support.Probe,Gap=support.ClosestGap,
                NoseAlong=CatapultRules.Finite(support.NoseAlong)?support.NoseAlong:along+NoseOffset(jet),Gear=down,
                Throttle=input==null?0:input.throttle,Brake=input==null?1:input.brake};
        }
        private bool Entry(Frame f,Lane lane)=>CatapultRules.IsCaptureEntry(f.Along,f.Cross,f.Heading,f.Speed,lane.Length,lane.Width)
            && Mathf.Abs(f.Height)<15f;
        private bool Eligible(Frame f,Lane lane)=>lane.FlatReady&&lane.Hardware!=null&&lane.Hardware.Alive&&(!shieldEnabled.Value||lane.Hardware.HasShield)&&CatapultRules.CanHook(Entry(f,lane),f.Contacts>=2&&CatapultRules.StableDeckApproach(f.VerticalSpeed),f.Gear,f.Speed);
        private string EntryStatus(Frame f,Lane lane){
            if(!lane.FlatReady)return "FLAT DECK CONVERSION FAILED - CHECK LOG";
            if(lane.Hardware==null||!lane.Hardware.Alive)return "CATAPULT HARDWARE UNAVAILABLE";
            if(shieldEnabled.Value&&!lane.Hardware.HasShield)return "BLAST DEFLECTOR UNAVAILABLE";
            if(!Entry(f,lane))return $"TAXI INTO CAT {lane.Number} BOX / FACE FORWARD";
            if(!f.Gear)return "LANDING GEAR DOWN REQUIRED";
            if(f.Contacts<2||!CatapultRules.StableDeckApproach(f.VerticalSpeed))return "WHEELS ON CARRIER DECK REQUIRED";
            if(f.Speed>CatapultRules.HookMaxSpeed)return "STOP TO CONNECT CATAPULT";
            return $"CAT {lane.Number} READY - PRESS {launchKey.Value} TO AUTO-ALIGN";
        }
        private bool ShieldReady(Lane lane)=>!shieldEnabled.Value||(lane.Hardware!=null&&lane.Hardware.ShieldRaised);
        private string HeldStatus(){
            if(aligning)return $"ALIGNING NOSE WHEEL TO CAT {held.Number}";
            if(!ShieldReady(held))return "CONNECTED - BLAST DEFLECTOR RAISING";
            if(displayed.Brake>.2f)return "CONNECTED - RELEASE BRAKES";
            if(displayed.Throttle<CatapultRules.FullThrottle)return "CONNECTED - ADVANCE TO FULL THROTTLE";
            if(trafficBlocked)return "CONNECTED - LAUNCH PATH OCCUPIED";
            return $"HOLD FULL THROTTLE {spool:F1} / {CatapultRules.SpoolSeconds:F1} S";
        }
        private void Update(){
            bool visualScene=valid&&enabledSetting.Value&&(GameManager.gameState==GameState.SinglePlayer||GameManager.gameState==GameState.Editor);
            if(!visualScene){if(aircraft||active!=null||held!=null||visible)ResetFlight(null);if(installedHardware.Count>0||flatDecks.Count>0||lanes.Count>0)ClearHardware();return;}
            if(Time.unscaledTime>=scanAt){scanAt=Time.unscaledTime+1.5f;Scan();}
            if(!LocalFlight(out var jet)){if(aircraft||active!=null||held!=null||visible)ResetFlight(null);TickHardware(null,false,false,0,false);return;}
            if(aircraft!=jet)ResetFlight(jet);
            if(active!=null||held!=null){
                bool stroke=active!=null;var lane=active??held;visible=true;ready=true;
                status=stroke?"CATAPULT LAUNCHING":HeldStatus();
                TickHardware(lane,true,stroke,displayed.NoseAlong,stroke||spool>0);
                if(GameManager.flightControlsEnabled&&LaunchPressed())requested=true;
                return;
            }
            nearby=null;float bestScore=float.PositiveInfinity;
            foreach(var lane in lanes){
                if(!lane.Refresh()||!Allied(jet,lane))continue;
                var offset=jet.transform.position-lane.Start;
                if(offset.sqrMagnitude>300f*300f)continue;
                var heading=Vector3.ProjectOnPlane(jet.transform.forward,lane.Ship.transform.up);
                float angle=heading.sqrMagnitude<.1f?180:Vector3.Angle(heading,lane.Forward);
                float score=CatapultRules.LaneScore(Vector3.Dot(offset,lane.Forward),Vector3.Dot(offset,lane.Side),angle,Vector3.Dot(offset,lane.Ship.transform.up),lane.Length,lane.Width);
                if(!lane.FlatReady||lane.Hardware==null||!lane.Hardware.Alive)score+=500;
                if(score<bestScore){bestScore=score;nearby=lane;}
            }
            visible=nearby!=null||Time.time<noticeUntil;ready=false;
            if(nearby==null){TickHardware(null,false,false,0,false);return;}
            displayed=Read(jet,nearby);
            if(Entry(displayed,nearby)&&(lastReportedContactCount!=displayed.Contacts||lastReportedLane!=nearby.Key)){lastReportedContactCount=displayed.Contacts;lastReportedLane=nearby.Key;LogSupport(jet,displayed);}
            ready=Eligible(displayed,nearby);status=EntryStatus(displayed,nearby);
            // Lining up alone never connects, moves the shuttle, or raises the shield.
            TickHardware(nearby,false,false,displayed.NoseAlong,ready);
            if(GameManager.flightControlsEnabled&&LaunchPressed()){
                if(ready){requestedLane=nearby;requested=true;}
                else {Tell("Not connected: "+status,2f);LogSupport(jet,displayed);}
            }
        }
        private void LogSupport(Aircraft jet,Frame f){Logger.LogInfo($"Alignment details CAT {nearby?.Number??0}: along={f.Along:F1}, lateral={f.Cross:F1}, heading={f.Heading:F1}, speed={f.Speed:F1}, vertical={f.VerticalSpeed:F2}, contacts={f.Contacts}, native={f.NativeContacts}, geometric={f.ProbeContacts}, gear found={f.KnownGear}, extended={f.ExtendedGear}, gap={f.Gap:F2}, gear state={jet.gearState}, deployed={jet.gearDeployed}, throttle={f.Throttle:F2}, brake={f.Brake:F2}");}
        private bool LaunchPressed(){
            if(launchKey.Value==Key.None)return false;
            if(Keyboard.current!=null&&Keyboard.current[launchKey.Value].wasPressedThisFrame)return true;
            if(!legacyKeyFailed&&Enum.TryParse<KeyCode>(launchKey.Value.ToString(),out var code)){
                try{return Input.GetKeyDown(code);}catch(InvalidOperationException){legacyKeyFailed=true;}
            }
            return false;
        }
        private float NoseOffset(Aircraft jet)=>Mathf.Clamp((jet.definition?.length??13f)*.28f,2.5f,7f);
        private void TickHardware(Lane selected,bool aligned,bool launching,float nose,bool canLaunch){
            foreach(var h in installedHardware.Values){
                bool focus=selected!=null&&selected.Hardware==h;
                h.Tick(focus&&aligned,focus&&launching,focus&&(aligned||launching)&&shieldEnabled.Value,nose,focus&&canLaunch,showSteam.Value);
            }
            shieldStatus=selected==null?"":!shieldEnabled.Value?"BLAST DEFLECTOR ANIMATION DISABLED":selected.Hardware==null?"DECK HARDWARE UNAVAILABLE":selected.Hardware.ShieldStatus;
        }
        private void ClearHardware(){ReleaseRestraint();foreach(var h in installedHardware.Values)h.Dispose();installedHardware.Clear();foreach(var f in flatDecks.Values)f.Dispose();flatDecks.Clear();secondaryLayouts.Clear();lanes.Clear();reported.Clear();scanAt=0;}
        private void OnDestroy(){ClearHardware();}
        private void Tell(string text,float duration=3f){notice=text;noticeLane=(active??held??nearby)?.Number??0;noticeUntil=Time.time+duration;Logger.LogInfo(text);}
        private void ReleaseRestraint(){if(restraint!=null){restraint.Dispose();restraint=null;}active=null;held=null;requestedLane=null;aligning=false;trafficBlocked=false;checkTrafficAt=0;spool=0;accelCommand=0;lostContact=0;}
        private void StopLaunch(string reason){ReleaseRestraint();requested=false;ready=false;Tell(reason,4f);}
        private void FixedUpdate(){
            if(!LocalFlight(out var jet)||jet!=aircraft){if(active!=null||held!=null)StopLaunch("Catapult released: pilot or simulation changed.");requested=false;requestedLane=null;return;}
            if(requested){
                requested=false;
                if(held!=null||active!=null){StopLaunch("CATAPULT DISCONNECTED / PILOT ABORT");return;}
                var lane=requestedLane??nearby;requestedLane=null;
                if(lane==null||!lane.Refresh()||!Allied(jet,lane)||!GameManager.flightControlsEnabled)return;
                var f=Read(jet,lane);
                if(!Eligible(f,lane)){Tell("Connection cancelled: alignment changed.");return;}
                try{
                    restraint=new DeckRestraint(jet,lane.Ship);
                    if(!restraint.Align(deckContacts,lane.Start,lane.Forward,lane.Side,out string reason)){StopLaunch("CONNECTION CANCELLED - "+reason);return;}
                    held=lane;nearby=lane;displayed=f;spool=0;lostContact=0;trafficBlocked=false;checkTrafficAt=0;aligning=true;alignUntil=Time.time+.5f;
                    Tell($"CAT {lane.Number} AUTO-ALIGN - SETTLING AIRFRAME",1f);return;
                }catch(Exception e){StopLaunch("Connection failed - check log.");Logger.LogError(e);return;}
            }
            if(held!=null){
                if(!held.Refresh()||!Allied(jet,held)||held.Hardware==null||!held.Hardware.Alive||restraint==null||!restraint.Alive){StopLaunch("CATAPULT DISCONNECTED - CARRIER / AIRCRAFT CHANGED");return;}
                var f=Read(jet,held);displayed=f;
                if(aligning){
                    if(f.Gear&&f.Contacts>=2&&f.Heading<=3f){
                        aligning=false;holdAlong=f.Along;holdCross=f.Cross;holdHeight=f.Height;lostContact=0;
                        Logger.LogInfo($"CATAPULT CONNECTED - CAT {held.Number} AUTO-ALIGNED heading={f.Heading:F2} cross={f.Cross:F2} support={f.Contacts}; joint-free holdback.");
                    }else if(Time.time>=alignUntil){StopLaunch("CATAPULT DISCONNECTED - AUTO-ALIGN DID NOT SETTLE");return;}
                    else return;
                }
                if(f.Contacts<2)lostContact+=Time.fixedDeltaTime;else lostContact=0;
                if(!f.Gear||lostContact>.65f||Mathf.Abs(f.Along-holdAlong)>2f||Mathf.Abs(f.Cross-holdCross)>2f||Mathf.Abs(f.Height-holdHeight)>1.5f||f.Heading>9f){StopLaunch("CATAPULT DISCONNECTED - HOLD POSITION LOST");return;}
                // Only horizontal carrier-relative velocity is corrected. Real suspension absorbs deck heave.
                float dt=Time.fixedDeltaTime;
                float alongDelta=CatapultRules.HoldDelta(f.Along-holdAlong,f.ForwardSpeed,dt);
                float crossDelta=CatapultRules.HoldDelta(f.Cross-holdCross,f.LateralSpeed,dt);
                restraint.ApplyPlanar(held.Forward*alongDelta+held.Side*crossDelta);
                if(Time.time>=checkTrafficAt){trafficBlocked=LaunchPathOccupied(jet,held,f.Along);checkTrafficAt=Time.time+.25f;}
                spool=CatapultRules.AdvanceSpool(spool,f.Throttle,f.Brake,ShieldReady(held)&&!trafficBlocked,GameManager.flightControlsEnabled,Time.fixedDeltaTime);
                if(spool<CatapultRules.SpoolSeconds)return;
                if(LaunchPathOccupied(jet,held,f.Along)){trafficBlocked=true;spool=0;return;}
                target=CatapultRules.Target(jet.definition?.aircraftInfo?.stallSpeed??0f,jet.definition?.aircraftParameters?.takeoffSpeed??0f);
                float windOffset=Vector3.Dot(held.DeckVelocity(jet.transform.position)-jet.GetWindVelocity(),held.Forward);
                target=Mathf.Max(target,CatapultRules.NormalLaunchTarget-windOffset);
                releaseNose=held.Hardware.TrackLength;initialNose=f.NoseAlong;initialSpeed=Mathf.Max(0,f.ForwardSpeed);
                strokeDistance=releaseNose-initialNose;
                if(strokeDistance<30f||!CatapultRules.Finite(target)||target>145f||CatapultRules.RequiredAcceleration(initialSpeed,target,strokeDistance-1.5f)>CatapultRules.MaximumAssist*.85f){StopLaunch("LAUNCH CANCELLED - INSUFFICIENT CATAPULT LENGTH");return;}
                active=held;held=null;launchedAt=Time.time;nextStrokeLog=launchedAt;accelCommand=0;lostContact=0;
                Tell($"CATAPULT STROKE CAT {active.Number} - {strokeDistance:F1} m, target {target*CatapultRules.KnotsPerMps:F0} kt",1f);
            }
            if(active==null)return;
            if(!active.Refresh()||!Allied(jet,active)||active.Hardware==null||!active.Hardware.Alive||restraint==null||!restraint.Alive){StopLaunch("Catapult released: carrier or aircraft changed.");return;}
            var frame=Read(jet,active);displayed=frame;
            if(Time.time>=nextStrokeLog){nextStrokeLog=Time.time+.35f;Logger.LogInfo($"CATAPULT TELEMETRY CAT {active.Number} stroke={frame.NoseAlong-initialNose:F1}/{strokeDistance:F1} m speed={frame.ForwardSpeed*CatapultRules.KnotsPerMps:F1}kt air={frame.IndicatedSpeed*CatapultRules.KnotsPerMps:F1}kt ship={frame.CarrierSpeed*CatapultRules.KnotsPerMps:F1}kt deck-forward={frame.DeckForwardSpeed*CatapultRules.KnotsPerMps:F1}kt height={frame.Height-holdHeight:F2} vertical={frame.VerticalSpeed:F2} pitch={Vector3.Dot(jet.transform.forward,active.Ship.transform.up):F3} contacts={frame.Contacts} cross={frame.Cross:F2} heading={frame.Heading:F1}");}
            if(frame.Contacts<1)lostContact+=Time.fixedDeltaTime;else lostContact=0;
            if(frame.NoseAlong>=releaseNose-.5f&&CatapultRules.AtReleaseSpeed(frame.ForwardSpeed,frame.IndicatedSpeed)){
                Logger.LogInfo($"CAT {active.Number} RELEASE TELEMETRY ship={frame.CarrierSpeed*CatapultRules.KnotsPerMps:F1}kt deck-forward={frame.DeckForwardSpeed*CatapultRules.KnotsPerMps:F1}kt aircraft-deck={frame.ForwardSpeed*CatapultRules.KnotsPerMps:F1}kt air={frame.IndicatedSpeed*CatapultRules.KnotsPerMps:F1}kt");
                StopLaunch($"LAUNCH COMPLETE CAT {active.Number} - {frame.IndicatedSpeed*CatapultRules.KnotsPerMps:F0} KT / FLY AWAY");return;
            }
            if(frame.NoseAlong>=active.Length-1f){StopLaunch($"SHORT LAUNCH / DECK LIMIT - {frame.IndicatedSpeed*CatapultRules.KnotsPerMps:F0} KT");return;}
            if(Time.time-launchedAt>=CatapultRules.MaximumDuration||frame.NoseAlong<initialNose-5f||Mathf.Abs(frame.Cross)>Mathf.Max(8,active.Width*.45f)||frame.Heading>25f||frame.Brake>.3f||frame.Throttle<.35f||!frame.Gear||frame.Height<holdHeight-2f||frame.Height>holdHeight+12f){StopLaunch($"CATAPULT RELEASED - LIMIT / PILOT ABORT (speed={frame.ForwardSpeed*CatapultRules.KnotsPerMps:F1}kt height={frame.Height-holdHeight:F2} contacts={frame.Contacts} heading={frame.Heading:F1})");return;}
            // Continuous distance-based speed curve; rate-limited per physics step, never a velocity teleport.
            float demand=CatapultRules.ProfileAcceleration(frame.ForwardSpeed,frame.NoseAlong-initialNose,strokeDistance-1.5f,initialSpeed,target);
            accelCommand=Mathf.MoveTowards(accelCommand,demand,150f*Time.fixedDeltaTime);
            float dv=accelCommand*Time.fixedDeltaTime;
            // Limit lateral assistance to the deck plane and only while supported.
            // Never lock pitch/roll, pull down, or exert load on a nose-gear attachment.
            float sideDv=frame.Contacts>0?CatapultRules.LateralDelta(frame.Cross-holdCross,frame.LateralSpeed,Time.fixedDeltaTime):0f;
            restraint.ApplyPlanar(active.Forward*dv+active.Side*sideDv);
        }
        private bool LaunchPathOccupied(Aircraft jet,Lane lane,float currentAlong){
            if(lane.Hardware==null)return true;
            float ownWidth=Mathf.Clamp(jet.definition?.width??10f,3f,40f);
            float ownLength=Mathf.Clamp(jet.definition?.length??13f,4f,45f);
            foreach(var other in Object.FindObjectsByType<Aircraft>(FindObjectsSortMode.None)){
                if(!other||other==jet||other.disabled)continue;
                var delta=other.transform.position-lane.Start;
                if(delta.sqrMagnitude>300f*300f)continue;
                float otherWidth=Mathf.Clamp(other.definition?.width??10f,3f,40f);
                float otherLength=Mathf.Clamp(other.definition?.length??13f,4f,45f);
                float clearance=(ownWidth+otherWidth)*.5f+1f;
                float longitudinal=(ownLength+otherLength)*.5f+1f;
                if(CatapultRules.TrafficBlocks(Vector3.Dot(delta,lane.Forward),Vector3.Dot(delta,lane.Side),Vector3.Dot(delta,lane.Ship.transform.up),
                    currentAlong,lane.Hardware.TrackLength,clearance,longitudinal))return true;
            }return false;
        }
        private static void Fill(Rect rect,Color color){
            var previous=GUI.color;GUI.color=color;GUI.DrawTexture(rect,Texture2D.whiteTexture);GUI.color=previous;
        }
        private static string CompactEntry(string raw){
            if(raw.StartsWith("Not connected: ",StringComparison.Ordinal))raw=raw.Substring(15);
            if(raw.IndexOf("FLAT DECK",StringComparison.OrdinalIgnoreCase)>=0)return "FLAT DECK UNAVAILABLE";
            if(raw.IndexOf("HARDWARE",StringComparison.OrdinalIgnoreCase)>=0)return "CATAPULT UNAVAILABLE";
            if(raw.IndexOf("DEFLECTOR UNAVAILABLE",StringComparison.OrdinalIgnoreCase)>=0)return "DEFLECTOR UNAVAILABLE";
            if(raw.IndexOf("WHEELS ON",StringComparison.OrdinalIgnoreCase)>=0)return "WHEELS ON DECK REQUIRED";
            if(raw.IndexOf("GEAR DOWN",StringComparison.OrdinalIgnoreCase)>=0)return "EXTEND LANDING GEAR";
            if(raw.IndexOf("STOP TO CONNECT",StringComparison.OrdinalIgnoreCase)>=0)return "STOP TO CONNECT";
            if(raw.IndexOf("READY",StringComparison.OrdinalIgnoreCase)>=0)return "READY TO CONNECT";
            return "ALIGN WITH CATAPULT";
        }
        private void OnGUI(){
            if(!visible||!hud.Value||!aircraft||!GameManager.flightControlsEnabled||GameManager.gameState!=GameState.SinglePlayer)return;
            var lane=active??held??nearby;
            bool showNotice=active==null&&held==null&&Time.time<noticeUntil&&!string.IsNullOrEmpty(notice);
            // The normal HUD is relevant only while taxiing near a capture zone or using the catapult.
            if(active==null&&held==null&&!showNotice&&!diagnosticHud.Value&&lane!=null&&
                (Mathf.Abs(displayed.Height)>12f||displayed.Along< -25f||displayed.Along>CatapultRules.EntryEnd(lane.Length)+25f||Mathf.Abs(displayed.Cross)>24f))return;
            int number=showNotice&&noticeLane>0?noticeLane:(lane?.Number??0);
            string headingText=number>0?$"JUGGERNAUT / CAT {number}":"JUGGERNAUT";
            string state="",hint="",value="";
            float progress=-1;
            Color accent=new Color(.74f,.79f,.83f);
            if(active!=null){
                accent=new Color(.40f,.85f,.99f);state="LAUNCHING";
                value=$"{Mathf.Max(0,displayed.IndicatedSpeed*CatapultRules.KnotsPerMps):F0} KT";
                progress=Mathf.Clamp01((displayed.NoseAlong-initialNose)/Mathf.Max(1,strokeDistance));
                hint=$"{launchKey.Value.ToString().ToUpperInvariant()}  Abort  •  200 KT minimum";
            }else if(held!=null){
                accent=new Color(.43f,.94f,.63f);
                hint=$"{launchKey.Value.ToString().ToUpperInvariant()}  Disconnect";
                if(aligning){state="ALIGNING";accent=new Color(.98f,.72f,.35f);}
                else if(!ShieldReady(held)){state="RAISING DEFLECTOR";accent=new Color(.98f,.72f,.35f);}
                else if(displayed.Brake>.2f){state="RELEASE BRAKES";accent=new Color(.98f,.72f,.35f);}
                else if(trafficBlocked){state="LAUNCH PATH OCCUPIED";accent=new Color(.98f,.72f,.35f);}
                else if(displayed.Throttle<CatapultRules.FullThrottle){state="ADVANCE TO FULL THROTTLE";hint+=shieldEnabled.Value?"  •  Deflector raised":"";}
                else{state="HOLD FULL THROTTLE";progress=Mathf.Clamp01(spool/CatapultRules.SpoolSeconds);value=$"{Mathf.Max(0,CatapultRules.SpoolSeconds-spool):F1} s";}
            }else if(showNotice){
                if(notice.StartsWith("LAUNCH COMPLETE",StringComparison.Ordinal)){
                    state="LAUNCH COMPLETE";accent=new Color(.43f,.94f,.63f);hint="Fly away";
                    int begin=notice.IndexOf(" - ",StringComparison.Ordinal);int end=notice.IndexOf(" KT",StringComparison.Ordinal);
                    if(begin>=0&&end>begin)value=notice.Substring(begin+3,end-begin);
                }else if(notice.StartsWith("Not connected: ",StringComparison.Ordinal)){
                    state=CompactEntry(notice);accent=new Color(.98f,.72f,.35f);hint="Taxi into the marked capture box";
                }else{
                    accent=new Color(.98f,.70f,.35f);
                    int split=notice.IndexOf(" - ",StringComparison.Ordinal);
                    string first=split>=0?notice.Substring(0,split):notice;
                    string reason=split>=0?notice.Substring(split+3):"";
                    if(first.IndexOf("DISCONNECTED",StringComparison.OrdinalIgnoreCase)>=0)state="DISCONNECTED";
                    else if(first.IndexOf("CANCELLED",StringComparison.OrdinalIgnoreCase)>=0)state="CANCELLED";
                    else if(first.IndexOf("SHORT LAUNCH",StringComparison.OrdinalIgnoreCase)>=0)state="SHORT LAUNCH";
                    else if(first.IndexOf("RELEASED",StringComparison.OrdinalIgnoreCase)>=0)state="CATAPULT RELEASED";
                    else state=first.ToUpperInvariant();
                    int debug=reason.IndexOf(" (",StringComparison.Ordinal);if(debug>=0)reason=reason.Substring(0,debug);
                    hint=string.IsNullOrWhiteSpace(reason)?"Taxi to a capture box":reason;
                }
            }else if(lane!=null){
                state=ready?"READY TO CONNECT":CompactEntry(status);
                accent=ready?new Color(.43f,.94f,.63f):new Color(.98f,.72f,.35f);
                hint=ready?$"{launchKey.Value.ToString().ToUpperInvariant()}  Connect":"Taxi into the marked capture box";
            }else return;
            if(header==null){
                header=new GUIStyle(GUI.skin.label){fontStyle=FontStyle.Bold,alignment=TextAnchor.MiddleLeft,clipping=TextClipping.Clip};
                hudStatus=new GUIStyle(GUI.skin.label){fontStyle=FontStyle.Bold,alignment=TextAnchor.MiddleLeft,clipping=TextClipping.Clip};
                hudValue=new GUIStyle(GUI.skin.label){fontStyle=FontStyle.Bold,alignment=TextAnchor.MiddleRight,clipping=TextClipping.Clip};
                detail=new GUIStyle(GUI.skin.label){alignment=TextAnchor.MiddleLeft,clipping=TextClipping.Clip};
            }
            float scale=Mathf.Clamp(Screen.height/1080f,.85f,1.4f);
            bool debugHud=diagnosticHud.Value&&lane!=null;
            float normalHeight=progress>=0?94f:77f;
            float panelWidth=debugHud?394f:318f;
            var box=new Rect(18*scale,Screen.height*.56f,panelWidth*scale,(normalHeight+(debugHud?55f:0))*scale);
            Rect R(float x,float y,float w,float h)=>new Rect(box.x+x*scale,box.y+y*scale,w*scale,h*scale);
            Fill(box,new Color(.035f,.055f,.075f,.83f));Fill(R(0,0,3,normalHeight+(debugHud?55f:0)),accent);
            Fill(R(8,24,panelWidth-16,1),new Color(.7f,.83f,.91f,.15f));
            header.fontSize=Mathf.RoundToInt(11*scale);hudStatus.fontSize=Mathf.RoundToInt(14*scale);
            hudValue.fontSize=Mathf.RoundToInt(14*scale);detail.fontSize=Mathf.RoundToInt(11*scale);
            header.normal.textColor=new Color(.76f,.84f,.90f);hudStatus.normal.textColor=accent;
            hudValue.normal.textColor=new Color(.94f,.97f,1f);detail.normal.textColor=new Color(.76f,.83f,.88f);
            GUI.Label(R(12,3,panelWidth-24,20),headingText,header);
            float valueWidth=string.IsNullOrEmpty(value)?0:76f;
            GUI.Label(R(12,28,panelWidth-24-valueWidth,25),state,hudStatus);
            if(valueWidth>0)GUI.Label(R(panelWidth-12-valueWidth,28,valueWidth,25),value,hudValue);
            if(progress>=0){
                Fill(R(12,55,panelWidth-24,4),new Color(.52f,.60f,.67f,.25f));
                if(progress>0)Fill(R(12,55,(panelWidth-24)*progress,4),accent);
            }
            GUI.Label(R(12,progress>=0?64:52,panelWidth-24,19),hint,detail);
            if(debugHud){
                Fill(R(12,normalHeight+2,panelWidth-24,1),new Color(.7f,.83f,.91f,.15f));
                GUI.Label(R(12,normalHeight+5,panelWidth-24,16),$"Along {displayed.Along:F0} m  |  Lateral {displayed.Cross:+0.0;-0.0;0.0} m  |  Heading {displayed.Heading:F0}°",detail);
                GUI.Label(R(12,normalHeight+21,panelWidth-24,16),$"Deck {displayed.ForwardSpeed*CatapultRules.KnotsPerMps:F0} kt  |  Air {displayed.IndicatedSpeed*CatapultRules.KnotsPerMps:F0} kt  |  Gear {displayed.Contacts}/{displayed.KnownGear}  |  Throttle {displayed.Throttle:P0}",detail);
                GUI.Label(R(12,normalHeight+37,panelWidth-24,16),$"{shieldStatus}  |  Ship {displayed.CarrierSpeed*CatapultRules.KnotsPerMps:F0} kt",detail);
            }
        }
    }
}


