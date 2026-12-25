using System;
namespace Patty5.CarrierCatapultLab {
    // These values are game-only tuning, not a model of real carrier machinery.
    public static class CatapultRules {
        public const string CarrierKey="Patty5_FleetCarrier_Catapult_v1";
        public static bool IsCustomCarrier(string definitionKey,string savedKey)=>string.Equals(definitionKey,CarrierKey,StringComparison.Ordinal)||string.Equals(savedKey,CarrierKey,StringComparison.Ordinal);
        public const float MaxCross=5f, MaxHeading=15f, MaxTaxiSpeed=9f, MinThrottle=.65f, EntryStart=5f;
        public const float MaximumAssist=90f, MinimumAssist=30f, MaximumDuration=7f;
        public const float KnotsPerMps=1.94384449f, MinimumLaunchSpeed=200f/KnotsPerMps, NormalLaunchTarget=202f/KnotsPerMps;
        public const float HookMaxSpeed=2.5f, FullThrottle=.98f, SpoolSeconds=3f;
        public const float CaptureHeading=40f, HoldMaxAcceleration=65f, LaunchLateralAcceleration=4f;
        public static bool Finite(float value)=>!float.IsNaN(value)&&!float.IsInfinity(value);
        public static float Clamp(float n,float min,float max)=>Math.Max(min,Math.Min(max,n));
        public static float Target(float stallKph,float takeoffMps=0f){
            if(!Finite(stallKph)||stallKph<=0)stallKph=193f;
            float reference=Finite(takeoffMps)&&takeoffMps>0?takeoffMps*1.08f:0f;
            return Clamp(Math.Max(Math.Max(stallKph/3.6f*1.27f,reference),NormalLaunchTarget),NormalLaunchTarget,130f);
        }
        public static float EntryEnd(float length)=>Clamp(length*.20f,12f,25f);
        public static float EntryHalfWidth(float width)=>Clamp(width*.35f,2f,MaxCross);
        public static bool WheelGapSupported(float gap)=>Finite(gap)&&gap>=-.65f&&gap<=.42f;
        public static bool SuspensionGapSupported(float gap,float travel)=>Finite(gap)&&Finite(travel)&&travel>.025f&&travel<5f&&gap>=-travel&&gap<=.35f;
        public static bool StableDeckApproach(float relativeVerticalSpeed)=>Finite(relativeVerticalSpeed)&&Math.Abs(relativeVerticalSpeed)<=1.4f;
        public static bool CanHook(bool aligned,bool supported,bool gearDown,float relativeSpeed)=>aligned&&supported&&gearDown&&Finite(relativeSpeed)&&relativeSpeed>=0&&relativeSpeed<=HookMaxSpeed;
        public static float AdvanceSpool(float current,float throttle,float brake,bool shieldReady,bool pilotControls,float dt){
            if(!Finite(current)||!Finite(throttle)||!Finite(brake)||!Finite(dt)||dt<=0||!shieldReady||!pilotControls||throttle<FullThrottle||brake>.2f)return 0;
            float next=current+dt;return next>=SpoolSeconds-.0001f?SpoolSeconds:Clamp(next,0,SpoolSeconds);
        }
        public static float ReferenceSpeed(float distance,float total,float start,float target){
            if(!Finite(distance)||!Finite(total)||!Finite(start)||!Finite(target)||total<=0)return 0;
            float fraction=Clamp(distance/total,0,1);return (float)Math.Sqrt(Math.Max(0,start*start+(target*target-start*start)*fraction));
        }
        public static float ProfileAcceleration(float current,float distance,float total,float initial,float target){
            if(!Finite(current)||!Finite(distance)||!Finite(total)||!Finite(initial)||!Finite(target)||total<=0)return 0;
            float reference=ReferenceSpeed(distance,total,initial,target);
            float nominal=RequiredAcceleration(initial,target,total);
            float remaining=total-distance;
            float required=remaining>1f?RequiredAcceleration(current,target,remaining):0;
            float response=nominal+(reference-current)*4f;
            if(remaining>0&&remaining<25f)response=Math.Max(response,required);
            if(current>target)response=Math.Min(response,(target-current)*4f);
            return Clamp(response,-20f,MaximumAssist);
        }
        public static bool AtReleaseSpeed(float deckSpeed,float indicatedSpeed)=>Finite(deckSpeed)&&Finite(indicatedSpeed)&&deckSpeed>=MinimumLaunchSpeed&&indicatedSpeed>=MinimumLaunchSpeed;
        public static bool IsEntry(float along,float cross,float heading,float relativeSpeed,float length,float width){
            return Finite(along)&&Finite(cross)&&Finite(heading)&&Finite(relativeSpeed)&&Finite(length)&&Finite(width)
                && length>=40f && along>=EntryStart && along<=EntryEnd(length) && Math.Abs(cross)<=EntryHalfWidth(width)
                && heading>=0 && heading<=MaxHeading && relativeSpeed>=0 && relativeSpeed<=MaxTaxiSpeed;
        }
        // Insert is an explicit request to center the aircraft; approach only needs rough alignment.
        public static bool IsCaptureEntry(float along,float cross,float heading,float relativeSpeed,float length,float width){
            return Finite(heading)&&heading>=0&&heading<=CaptureHeading&&IsEntry(along,cross,0,relativeSpeed,length,width);
        }
        public static float HoldDelta(float error,float velocity,float dt){
            if(!Finite(error)||!Finite(velocity)||!Finite(dt)||dt<=0)return 0;
            float desired=Clamp(-error*6f,-2f,2f);
            return Clamp(desired-velocity,-HoldMaxAcceleration*dt,HoldMaxAcceleration*dt);
        }
        public static float LateralDelta(float crossError,float lateralSpeed,float dt){
            if(!Finite(crossError)||!Finite(lateralSpeed)||!Finite(dt)||dt<=0)return 0;
            float desired=Clamp(-crossError*2f,-1.6f,1.6f);
            return Clamp(desired-lateralSpeed,-LaunchLateralAcceleration*dt,LaunchLateralAcceleration*dt);
        }
        // Prefer the actual capture box, not whichever runway origin happens to be closest.
        public static float LaneScore(float along,float cross,float heading,float height,float length,float width){
            if(!Finite(along)||!Finite(cross)||!Finite(heading)||!Finite(height)||!Finite(length)||!Finite(width)||length<40||width<=0)return float.PositiveInfinity;
            float first=EntryStart,last=EntryEnd(length),half=EntryHalfWidth(width);
            bool inside=along>=first&&along<=last&&Math.Abs(cross)<=half&&heading<=CaptureHeading&&Math.Abs(height)<15f;
            float dx=Math.Max(0,Math.Abs(cross)-half),dz=along<first?first-along:along>last?along-last:0;
            if(inside)return Math.Abs(cross)*3f+Math.Abs(along-(first+last)*.5f)*.08f+heading*.02f;
            return 100f+(float)Math.Sqrt(dx*dx+dz*dz)+Math.Abs(height)*.5f+heading*.025f;
        }
        public static bool TrafficBlocks(float otherAlong,float otherCross,float otherHeight,float strokeStart,float release,float clearance,float longitudinalClearance){
            return Finite(otherAlong)&&Finite(otherCross)&&Finite(otherHeight)&&Math.Abs(otherHeight)<5f&&
                otherAlong>=strokeStart-longitudinalClearance&&otherAlong<=release+longitudinalClearance&&Math.Abs(otherCross)<clearance;
        }
        public static bool CanEngage(bool eligible,bool wheelsOnDeck,bool gearLocked,float throttle,float brake){
            return eligible&&wheelsOnDeck&&gearLocked&&Finite(throttle)&&Finite(brake)&&throttle>=MinThrottle&&brake>=0&&brake<=.2f;
        }
        public static float RequiredAcceleration(float speed,float target,float available){
            if(!Finite(speed)||!Finite(target)||!Finite(available)||available<=0||target<=0)return 0;
            float v=Math.Max(0,speed);
            return Math.Max(0,(target*target-v*v)/(2*available));
        }
        public static float Assist(float speed,float target,float acceleration,float dt){
            if(!Finite(speed)||!Finite(target)||!Finite(acceleration)||!Finite(dt)||dt<=0||acceleration<=0)return 0;
            return Math.Max(0,Math.Min(target-speed,Math.Min(MaximumAssist,acceleration)*dt));
        }
        public static float ShieldAngle(float current,bool raise,float dt){
            if(!Finite(current)||!Finite(dt)||dt<0)return 0;
            float position=Clamp(current,0,66),target=raise?66f:0f;
            return position<target?Math.Min(target,position+65f*dt):Math.Max(target,position-65f*dt);
        }
    }
}




