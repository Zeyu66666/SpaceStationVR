using UnityEngine;

namespace SpaceStationVR.Dawn
{
    /// <summary>
    /// The teaching rig is a scaled model, not a set of spacecraft operating limits.
    /// No timers run against the player. Only the blower test and a user-started pump advance with time.
    /// </summary>
    public sealed class OrbitShift
    {
        public ImpulseTrainer Training {get;}=new ImpulseTrainer();
        public const int Fan = 1, Grow = 2, Camera = 4;
        public const int Steps = 10;
        public const float FlowSeconds = 1.65f;
        public const int SolarRating = 120;
        public const int ChargeReserve = 32;

        public int Variant { get; private set; }
        public int LoadMask { get; private set; }
        public int AirLeft { get; private set; }
        public int AirRight => Steps - AirLeft;
        public int Demand => Variant == 0 ? 6 : Variant == 1 ? 4 : 7;
        public int FanWatts => Variant == 0 ? 40 : Variant == 1 ? 36 : 42;
        public int LampWatts => Variant == 0 ? 30 : Variant == 1 ? 42 : 34;
        public int CameraWatts => Variant == 0 ? 45 : Variant == 1 ? 34 : 38;
        public int Capacity => Variant == 0 ? 85 : Variant == 1 ? 80 : 84;
        public bool Has(int load) => (LoadMask & load) != 0;
        public int Consumption => (Has(Fan) ? FanWatts : 0) + (Has(Grow) ? LampWatts : 0) + (Has(Camera) ? CameraWatts : 0);
        public bool Powered => Has(Fan) && (Has(Grow) || Has(Camera)) && Consumption <= Capacity;
        public bool EarthMission => Has(Camera) && !Has(Grow);
        public string Subject => EarthMission ? "地球摄影" : "幼苗观察";
        public bool Testing { get; private set; }
        public float FlowProgress { get; private set; }
        public bool TestComplete => !Testing && FlowProgress >= 1;
        public bool Ventilated => TestComplete && AirLeft == Demand;
        public int FlowAttempts { get; private set; }
        public int Low => Variant == 0 ? 55 : Variant == 1 ? 45 : 60;
        public int High => Low + 15;
        public float Moisture { get; private set; }
        public int Water => Mathf.RoundToInt(Moisture);
        public bool Pumping { get; private set; }
        public bool Irrigated => !Pumping && Water >= Low && Water <= High;
        public int CheckFailures { get; private set; }
        public int HandledMask { get; private set; }
        public bool FieldRecord { get; private set; }
        public bool Independent => HandledMask == 7 && CheckFailures == 0;
        public int Revision { get; private set; }
        public bool Guided { get; private set; }
        public bool Running { get; private set; }
        public bool SolarVerified { get; private set; }
        public int Mastered { get; private set; }
        int reviewMask;
        // Shaded radiator with an internal heat load. Opening louvers raises the effective
        // emittance. Values are accelerated teaching cases rather than engineering telemetry.
        public float ApparatusTemperature { get; private set; }
        public int InitialTemperature => Variant==1?7:Variant==2?32:37;
        public bool LouversOpen { get; private set; }
        public bool HeatTrial { get; private set; }
        public bool HeatMeasured { get; private set; }
        public bool TemperatureSafe => !HeatTrial && HeatMeasured && ApparatusTemperature>=16 && ApparatusTemperature<=26;
        public bool ThermalVerified { get; private set; }
        public const float HeatSeconds=1.5f;
        float heatStart, heatTarget, heatTime;
        public int SolarAngle { get; private set; }
        public int MinimumSolarWatts => (Powered ? Consumption : FanWatts + LampWatts) + ChargeReserve;
        public int SolarWatts => Mathf.RoundToInt(SolarRating * Mathf.Cos(SolarAngle * Mathf.Deg2Rad));
        public bool Tracking => SolarWatts >= MinimumSolarWatts;

        public void Begin(int shift, bool guided)
        {
            Training.Reset();
            Variant = Mathf.Abs(shift % 3);
            Guided = guided;
            Running = true;
            CheckFailures = HandledMask = FlowAttempts = 0;
            FieldRecord = SolarVerified = ThermalVerified = HeatTrial = HeatMeasured = false;
            ApparatusTemperature=InitialTemperature;
            LouversOpen=InitialTemperature<16;
            Mastered = reviewMask = 0;
            SolarAngle = Variant == 1 ? -60 : Variant == 2 ? 75 : 60;
            for (int i = 0; i < 3; ++i) ResetDevice(i);
        }

        public void Reset()
        {
            Begin(0, false);
            Running = false;
        }

        public void Stop()
        {
            Running = Pumping = Testing = HeatTrial = false;
            Revision++;
        }

        public void ResetDevice(int index)
        {
            if (index == 0)
            {
                LoadMask = Guided ? Fan | Grow : Fan | Grow | Camera;
                SolarVerified = false;
            }
            if (index == 1)
            {
                AirLeft = Guided ? Demand : (Variant == 1 ? 7 : 3);
                Testing = false;
                FlowProgress = Guided ? 1 : 0;
            }
            if (index == 2)
            {
                Pumping = false;
                Moisture = Guided ? Low + 5 : (Variant == 2 ? 90 : 15);
            }
            HandledMask &= ~(1 << index);
            Revision++;
        }

        public bool Ready(int index) => index == 0 ? Powered : index == 1 ? Ventilated : index == 2 && Irrigated;
        public bool Locked(int index) => (HandledMask & (1 << index)) != 0;

        // A submission is explicit. Inspecting either option or making a fine adjustment is free.
        public bool Submit(int index)
        {
            if (!Running || index < 0 || index > 2) return false;
            if (Locked(index)) return true;
            if (index == 1 && Testing) return false;
            if (!Ready(index))
            {
                CheckFailures++;
                Revision++;
                return false;
            }
            HandledMask |= 1 << index;
            Revision++;
            return true;
        }

        public bool Key(int index, int key)
        {
            if (!Running || Guided || index < 0 || index > 2 || Locked(index) || key < 0 || key > 2) return false;
            switch (index)
            {
                case 0:
                    LoadMask ^= 1 << key;
                    break;
                case 1:
                    if (Testing) return false;
                    if (key == 1)
                    {
                        Testing = true;
                        FlowAttempts++;
                    }
                    else AirLeft = Mathf.Clamp(AirLeft + (key == 0 ? 1 : -1), 0, Steps);
                    FlowProgress = 0;
                    break;
                case 2:
                    if (key == 1)
                    {
                        if (Moisture >= 100) return false;
                        Pumping = !Pumping;
                    }
                    else
                    {
                        Pumping = false;
                        Moisture = Mathf.Clamp(Water + (key == 0 ? -5 : 5), 0, 100);
                    }
                    break;
            }
            Revision++;
            return true;
        }

        public void Advance(float seconds)
        {
            if (!Running || seconds <= 0) return;
            Training.Advance(seconds);
            if(HeatTrial)
            {
                heatTime=Mathf.Min(HeatSeconds,heatTime+seconds);
                ApparatusTemperature=Mathf.SmoothStep(heatStart,heatTarget,heatTime/HeatSeconds);
                if(heatTime>=HeatSeconds)
                {
                    HeatTrial=false;
                    HeatMeasured=true;
                    if(!TemperatureSafe) CheckFailures++;
                }
                Revision++;
            }
            if (Testing)
            {
                FlowProgress = Mathf.Min(1, FlowProgress + seconds / FlowSeconds);
                if (FlowProgress >= 1)
                {
                    Testing = false;
                    if (AirLeft != Demand) CheckFailures++;
                    Revision++;
                }
            }
            if (Pumping)
            {
                int before = Water;
                Moisture = Mathf.Min(100, Moisture + 14f * seconds);
                if (Moisture >= 100) Pumping = false;
                if (Water != before || !Pumping) Revision++;
            }
        }

        public void TurnWing(int direction)
        {
            if (!Running || Guided || SolarVerified || direction == 0) return;
            SolarAngle = Mathf.Clamp(SolarAngle + (direction > 0 ? 15 : -15), -90, 90);
            Revision++;
        }

        public bool TryLouvers(bool open)
        {
            if(!Running || Guided || HeatTrial || ThermalVerified) return false;
            LouversOpen=open;
            heatStart=ApparatusTemperature;
            // Each trial compares the same starting load and environment.
            heatTarget=InitialTemperature<16?(open?4:19):(open?22:InitialTemperature+3);
            heatTime=0;
            HeatTrial=true;
            HeatMeasured=false;
            Revision++;
            return true;
        }

        public bool ConfirmThermal()
        {
            if(!Running || Guided || !TemperatureSafe) return false;
            ThermalVerified=true;
            Revision++;
            return true;
        }

        public bool VerifySolar()
        {
            if (SolarVerified) return true;
            if (!Running || Guided || !Powered || !Locked(0)) return false;
            if (!Tracking)
            {
                CheckFailures++;
                Revision++;
                return false;
            }
            SolarVerified=true;
            Revision++;
            return true;
        }

        public bool Studied(int topic) => topic>=0 && topic<5 && (reviewMask & (1<<topic))!=0;

        public bool MarkUnderstood(int topic)
        {
            if (topic<0 || topic>=5 || Studied(topic) || (topic==3 && !SolarVerified) || (topic==4 && !ThermalVerified)) return false;
            reviewMask|=1<<topic;
            Mastered++;
            Revision++;
            return true;
        }

        public bool Record()
        {
            if (!Running || Guided || FieldRecord || !Locked(0)) return false;
            FieldRecord = true;
            Revision++;
            return true;
        }

        public string WhyBlocked(int index)
        {
            if (index == 0)
            {
                if (!Has(Fan)) return "风机断电，呼出的气体会在身边积聚";
                if (Consumption > Capacity) return "超出电池功率上限，关掉一件科研设备";
                return "还可带一项研究，选补光灯或相机";
            }
            if (index == 1)
            {
                if (Testing) return "试吹中，观察两个舱段的气流";
                if (!TestComplete) return "调好两侧风量，再按中键试吹";
                return AirLeft < Demand ? "住舱换气不足，把更多风送向住舱" : "实验舱换气不足，把更多风送向实验舱";
            }
            if (Pumping) return "水仍在流动，先停泵再读数";
            return Water > High ? "水挤占根部空气，回吸多余水分" : "根区偏干，开启水泵或点滴补水";
        }
    }
}