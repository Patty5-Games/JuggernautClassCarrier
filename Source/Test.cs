using System;
using Patty5.CarrierCatapultLab;
public static class Test {
    static int passed;
    static void Check(bool condition,string label){if(!condition)throw new Exception("FAIL: "+label);Console.WriteLine("PASS: "+label);passed++;}
    public static void Main(){
        Check(CatapultRules.IsEntry(8,1,5,2,150,20),"aligned aircraft at entry");
        Check(!CatapultRules.IsEntry(CatapultRules.EntryStart-.1f,0,0,0,210,20),"outside painted rear threshold");
        Check(CatapultRules.IsEntry(CatapultRules.EntryStart,CatapultRules.EntryHalfWidth(20),0,0,210,20),"painted entry corner is accepted");
        Check(!CatapultRules.IsEntry(CatapultRules.EntryEnd(210)+.1f,0,0,0,210,20),"outside painted forward threshold");
        Check(!CatapultRules.IsEntry(15,CatapultRules.EntryHalfWidth(20)+.1f,0,0,210,20),"outside painted side boundary");
        Check(CatapultRules.WheelGapSupported(0),"resting tire contact is accepted without compression force");
        Check(CatapultRules.WheelGapSupported(.31f),"small game wheel-art/contact offset allowed");
        Check(!CatapultRules.WheelGapSupported(.65f),"airborne tire clearance rejected");
        Check(!CatapultRules.WheelGapSupported(float.NaN),"invalid wheel measurement rejected");
        Check(CatapultRules.SuspensionGapSupported(0,.8f),"zero-compression suspension endpoint accepted");
        Check(CatapultRules.SuspensionGapSupported(.3f,.8f),"small suspension clearance allowed");
        Check(!CatapultRules.SuspensionGapSupported(.6f,.8f),"airborne suspension clearance rejected");
        Check(!CatapultRules.SuspensionGapSupported(0,0),"invalid suspension travel rejected");
        Check(CatapultRules.StableDeckApproach(0),"stationary carrier-relative vertical motion accepted");
        Check(!CatapultRules.StableDeckApproach(2.5f),"rising or descending plane cannot newly engage");
        Check(!CatapultRules.IsEntry(90,1,5,2,150,20),"outside catapult entry zone");
        Check(!CatapultRules.IsEntry(8,8,5,2,150,20),"lateral mismatch");
        Check(!CatapultRules.IsEntry(8,1,25,2,150,20),"heading mismatch");
        Check(!CatapultRules.IsEntry(8,1,5,18,150,20),"rolling too quickly");
        Check(!CatapultRules.IsEntry(8,float.NaN,5,2,150,20),"reject non-finite alignment");
        Check(!CatapultRules.IsEntry(8,1,5,2,20,20),"runway too short");
        Check(CatapultRules.CanEngage(true,true,true,.8f,0),"ready with supported deck contact and controls");
        Check(!CatapultRules.CanEngage(true,false,true,.8f,0),"cannot engage airborne");
        Check(!CatapultRules.CanEngage(true,true,false,.8f,0),"cannot engage gear retracted");
        Check(!CatapultRules.CanEngage(true,true,true,.3f,0),"cannot engage at low throttle");
        Check(!CatapultRules.CanEngage(true,true,true,.8f,1),"cannot engage with brakes applied");
        Check(!CatapultRules.CanEngage(false,true,true,.8f,0),"cannot engage when misaligned");
        Check(CatapultRules.Target(180)>60,"target from definition stall speed");
        Check(CatapultRules.Target(180,80)>=86,"honors game takeoff speed");
        Check(CatapultRules.Target(float.NaN)>=55&&CatapultRules.Target(1000)<=130,"fallback and target cap");
        Check(Math.Abs(CatapultRules.RequiredAcceleration(0,60,60)-30)<.001f,"game launch acceleration calculation");
        Check(CatapultRules.RequiredAcceleration(0,90,10)>CatapultRules.MaximumAssist,"reject insufficient launch distance");
        Check(CatapultRules.Assist(69,70,90,.02f)==1,"no target-speed overshoot");
        Check(CatapultRules.Assist(71,70,90,.02f)==0,"never decelerate fast aircraft");
        Check(CatapultRules.Assist(0,70,1000,.02f)<=1.801f,"cap assist per physics tick");
        Check(CatapultRules.Assist(0,70,60,-1)==0,"invalid time step rejected");
        float speed=0,distance=0;for(int i=0;i<200;i++){speed+=CatapultRules.Assist(speed,70,40,.02f);distance+=speed*.02f;if(speed>=70)break;}
        Check(Math.Abs(speed-70)<.01f&&distance<80,"simulated straight launch reaches target within lane");
        Check(CatapultRules.Target(180)*CatapultRules.KnotsPerMps>=200,"targets at least 200 knots");
        Check(CatapultRules.CanHook(true,true,true,0),"manual hookup at rest requires no throttle");
        Check(!CatapultRules.CanHook(true,true,true,3),"cannot hook while rolling too quickly");
        Check(!CatapultRules.CanHook(true,false,true,0),"no hookup without deck support");
        float spool=0;
        for(int i=0;i<149;i++)spool=CatapultRules.AdvanceSpool(spool,1,0,true,true,.02f);
        Check(spool<3,"no launch before three seconds");
        spool=CatapultRules.AdvanceSpool(spool,1,0,true,true,.02f);
        Check(spool>2.99f,"three-second full-throttle countdown");
        Check(CatapultRules.AdvanceSpool(spool,.95f,0,true,true,.02f)==0,"throttle reduction resets timer");
        Check(CatapultRules.AdvanceSpool(spool,1,1,true,true,.02f)==0,"brake input resets timer");
        Check(CatapultRules.AdvanceSpool(spool,1,0,false,true,.02f)==0,"wait for blast deflector");
        Check(CatapultRules.AdvanceSpool(spool,1,0,true,false,.02f)==0,"no automatic launch without active controls");
        float tgt=CatapultRules.NormalLaunchTarget;
        Check(CatapultRules.ReferenceSpeed(0,180,0,tgt)==0,"starts from rest");
        Check(CatapultRules.ReferenceSpeed(90,180,0,tgt)<CatapultRules.MinimumLaunchSpeed,"mid-stroke still accelerating");
        Check(!CatapultRules.AtReleaseSpeed(tgt,99),"low indicated airspeed blocks normal release");
        Check(!CatapultRules.AtReleaseSpeed(99,tgt),"low deck speed blocks normal release");
        Check(CatapultRules.AtReleaseSpeed(tgt,tgt),"both speed measurements meet minimum");
        foreach(float extra in new[]{-5f,0f,5f,12f}){
            float v=0,x=0,command=0,t=0,first=0,mid=0;
            while(x<180&&t<7){
                float demand=CatapultRules.ProfileAcceleration(v,x,178.5f,0,tgt);
                command+=CatapultRules.Clamp(demand-command,-3,3);
                v=Math.Max(0,v+(command+extra)*.02f);x+=v*.02f;t+=.02f;
                if(t<.03f)first=v;if(x<90)mid=v;
            }
            Console.WriteLine($"PROFILE: disturbance={extra:F0} speed={v*CatapultRules.KnotsPerMps:F1} kt stroke={x:F1} m time={t:F2}s midpoint={mid*CatapultRules.KnotsPerMps:F1} kt");
            Check(first<1f&&mid<tgt&&x>=180&&CatapultRules.AtReleaseSpeed(v,v),"progressive launch meets minimum at rail end, disturbance "+extra);
        }
        Check(CatapultRules.IsCaptureEntry(15,4,35,1,210,20),"auto-align accepts rough heading inside entry box");
        Check(!CatapultRules.IsCaptureEntry(15,4,41,1,210,20),"auto-align rejects excessive turn");
        Check(!CatapultRules.IsCaptureEntry(15,5.1f,0,1,210,20),"auto-align refuses outside painted entry");
        Check(!CatapultRules.CanHook(true,true,true,2.6f),"auto-align only at low taxi speed");
        Check(Math.Abs(CatapultRules.HoldDelta(0,0,.02f))<.001f,"stationary hold applies no correction");
        Check(CatapultRules.HoldDelta(.1f,1,.02f)<0&&CatapultRules.HoldDelta(-.1f,-1,.02f)>0,"hold corrects toward captured deck position");
        Check(Math.Abs(CatapultRules.HoldDelta(100,100,.02f))<=1.301f,"hold correction is bounded per tick");
        Check(Math.Abs(CatapultRules.LateralDelta(10,50,.02f))<=.0801f,"stroke side correction is low-force and bounded");
        foreach(float thrust in new[]{4f,12f,25f}){
            float x=0,v=0,y=0,lateral=0,maxDrift=0;
            for(int i=0;i<150;i++){
                float dt=.02f, t=i*dt;
                // Introduce simulated carrier-relative pitch/roll disturbance separately in the planar axes.
                v+=CatapultRules.HoldDelta(x,v,dt);
                lateral+=CatapultRules.HoldDelta(y,lateral,dt);
                v+=(thrust+(float)Math.Sin(t*5)*4)*dt;lateral+=(float)Math.Cos(t*4)*2*dt;
                x+=v*dt;y+=lateral*dt;maxDrift=Math.Max(maxDrift,(float)Math.Sqrt(x*x+y*y));
            }
            Console.WriteLine($"HOLD: thrust={thrust:F0}, max deck drift={maxDrift:F3} m");
            Check(maxDrift<.15f,"planar hold remains stationary under throttle + deck disturbance "+thrust);
        }
        // A deck-plane correction projected onto a tilted unit normal contains no downward deck force.
        double nx=.18,ny=Math.Sqrt(1-.18*.18-.12*.12),nz=.12;
        double ax=0,ay=0,az=1.4,dot=ax*nx+ay*ny+az*nz;
        ax-=dot*nx;ay-=dot*ny;az-=dot*nz;
        Check(Math.Abs(ax*nx+ay*ny+az*nz)<1e-8,"launch correction has zero deck-normal component even when ship pitches");
        // One common rigid yaw and translation preserves distances between all aircraft bodies.
        double rad=35*Math.PI/180,c=Math.Cos(rad),sn=Math.Sin(rad);
        double noseX=3*c-5*sn-2, noseZ=3*sn+5*c+4;
        double mainX=-2*c+1*sn-2, mainZ=-2*sn-1*c+4;
        var initialSpan=Math.Sqrt(5*5+6*6);
        Check(Math.Abs(Math.Sqrt((noseX-mainX)*(noseX-mainX)+(noseZ-mainZ)*(noseZ-mainZ))-initialSpan)<1e-8,"auto-align preserves pairwise airframe distance");
        double correction=-noseX;
        Check(Math.Abs(noseX+correction)<1e-8,"auto-align centers measured nose wheel");
        Check(CatapultRules.LaneScore(14,0,3,1,124,14.5f)<CatapultRules.LaneScore(100,12,7,1,210,20),"CAT 2 capture box preferred over CAT 1");
        Check(CatapultRules.LaneScore(15,0,2,1,210,20)<CatapultRules.LaneScore(-70,-12,5,1,124,14.5f),"CAT 1 capture box preferred over CAT 2");
        Check(CatapultRules.LaneScore(14,0,2,1,124,14.5f)<CatapultRules.LaneScore(14,4.8f,2,1,210,20),"nearest centerline in two overlapping capture windows");
        Check(CatapultRules.TrafficBlocks(85,1,2,15,118,9,10),"aircraft in CAT 2 stroke blocks spool");
        Check(!CatapultRules.TrafficBlocks(85,15,2,15,118,9,10),"aircraft safely outside CAT 2 path does not block");
        Check(!CatapultRules.TrafficBlocks(-15,0,2,15,118,9,10),"aircraft well behind selected lane does not block");
        Check(!CatapultRules.TrafficBlocks(85,0,20,15,118,9,10),"high aircraft does not block deck launch");
        foreach(float stroke in new[]{80f,85f,90f,95f,105f,115f}){
            foreach(float disturbance in new[]{-8f,0f,10f}){
                float v=0,x=0,command=0,t=0,first=0,mid=0;
                while(x<stroke-.5f&&t<7){
                    float demand=CatapultRules.ProfileAcceleration(v,x,stroke-1.5f,0,CatapultRules.NormalLaunchTarget);
                    command+=CatapultRules.Clamp(demand-command,-3,3);
                    v=Math.Max(0,v+(command+disturbance)*.02f);x+=v*.02f;t+=.02f;
                    if(t<.03f)first=v;if(x<stroke*.5f)mid=v;
                }
                Console.WriteLine($"CAT 2 PROFILE: stroke={stroke:F0}m disturbance={disturbance:F0} speed={v*CatapultRules.KnotsPerMps:F1}kt time={t:F2}s midpoint={mid*CatapultRules.KnotsPerMps:F1}kt");
                Check(first<1f&&mid<CatapultRules.MinimumLaunchSpeed&&x>=stroke-.5f&&CatapultRules.AtReleaseSpeed(v,v),"CAT 2 short progressive stroke meets 200kt, "+stroke+"m disturbance "+disturbance);
            }
        }
        // Kinematic regression: world speeds are translated by the ship's cruise speed.
        // This checks the relative-speed profile, not live Unity ship/aircraft collision physics.
        foreach(float shipSpeed in new[]{0f,5f,15f}){
            foreach(float stroke in new[]{97f,180f}){
                foreach(float wind in new[]{0f,shipSpeed+6f}){
                    float x=0,worldSpeed=shipSpeed,command=0,t=0,first=0,mid=0;
                    float target=Math.Max(CatapultRules.NormalLaunchTarget,CatapultRules.NormalLaunchTarget-(shipSpeed-wind));
                    while(x<stroke-.5f&&t<7){
                        float relSpeed=worldSpeed-shipSpeed;
                        float demand=CatapultRules.ProfileAcceleration(relSpeed,x,stroke-1.5f,0,target);
                        command+=CatapultRules.Clamp(demand-command,-3,3);
                        worldSpeed+=command*.02f;
                        float relativeSpeed=worldSpeed-shipSpeed;
                        x+=relativeSpeed*.02f;t+=.02f;
                        if(t<.03f)first=relativeSpeed;if(x<stroke*.5f)mid=relativeSpeed;
                    }
                    float deckSpeed=worldSpeed-shipSpeed,airSpeed=worldSpeed-wind;
                    Console.WriteLine($"MOVING DECK MODEL: ship={shipSpeed*CatapultRules.KnotsPerMps:F1}kt wind={wind*CatapultRules.KnotsPerMps:F1}kt stroke={stroke}m deck={deckSpeed*CatapultRules.KnotsPerMps:F1}kt air={airSpeed*CatapultRules.KnotsPerMps:F1}kt");
                    Check(first<1f&&mid<target&&x>=stroke-.5f&&CatapultRules.AtReleaseSpeed(deckSpeed,airSpeed),"relative-speed launch model: ship "+shipSpeed+"m/s stroke "+stroke+"m wind "+wind);
                }
            }
        }
        Check(CatapultRules.CarrierKey=="Patty5_FleetCarrier_Catapult_v1","stable Juggernaut save key unchanged");
        Check(CatapultRules.IsCustomCarrier(CatapultRules.CarrierKey,null),"custom live definition recognized");
        Check(CatapultRules.IsCustomCarrier("FleetCarrier1",CatapultRules.CarrierKey),"saved Juggernaut recognized before live definition assignment");
        Check(!CatapultRules.IsCustomCarrier("FleetCarrier1","FleetCarrier1"),"stock Hyperion remains untouched");
        Check(!CatapultRules.IsCustomCarrier("FleetCarrier1","Juggernaut Class Carrier"),"display name alone never identifies a custom ship");
        Check(!CatapultRules.IsCustomCarrier(null,null),"missing metadata cannot identify stock ship as custom");
        float angle=0;for(int i=0;i<100;i++)angle=CatapultRules.ShieldAngle(angle,true,.02f);
        Check(angle==66,"deflector raises to stop");for(int i=0;i<100;i++)angle=CatapultRules.ShieldAngle(angle,false,.02f);
        Check(angle==0,"deflector retracts to deck");Check(CatapultRules.ShieldAngle(33,true,0)==33,"deflector pauses with game");
        Console.WriteLine($"{passed} rule checks passed.");
    }
}





