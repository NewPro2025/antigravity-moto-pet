using System;
using System.IO;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Windows;
using System.Windows.Media;

namespace AntigravityMotoPet
{
    public enum PetKind
    {
        Motorcycle = 0,
        CR7FreeKick = 1
    }

    public enum TrackMode
    {
        TopPatrol = 0,        // 顶部直道来回漂移掉头（不倒挂）
        Orbit25D = 1,         // 2.5D 立体椭圆环绕（始终正向直立不倒挂）
        SprintOnType = 2,     // 平时停在顶部左侧，打字时喷火冲刺
        FullLoop = 3,         // 360° 反重力全边框环绕
        StationarySpeed = 4   // 原地高速狂飙（固定位置 · 疾速风线）
    }

    public class BikeSkin
    {
        public string Name;
        public string ResourceName;
        public string RearWheelResource;
        public string FrontWheelResource;
        public Color AccentColor;
        public Color AntiGravGlow;

        // Exact pixel-measured normalized (0..1) wheel & exhaust anchors on the tightly cropped sprite
        public double RearAxleX;
        public double RearAxleY;
        public double RearWheelR;   // relative to sprite height
        public double FrontAxleX;
        public double FrontAxleY;
        public double FrontWheelR;  // relative to sprite height
        public double ExhaustTipX;
        public double ExhaustTipY;

        public static readonly BikeSkin[] Presets = new BikeSkin[]
        {
            new BikeSkin
            {
                Name = "红蓝赛道 #53 (参考图同款)",
                ResourceName = "moto_53.png",
                RearWheelResource = "moto_53_wheel_rear.png",
                FrontWheelResource = "moto_53_wheel_front.png",
                AccentColor = Color.FromRgb(239, 68, 68),
                AntiGravGlow = Color.FromRgb(56, 189, 248),
                RearAxleX = 0.1583,
                RearAxleY = 0.7491,
                RearWheelR = 0.2472,
                FrontAxleX = 0.8405,
                FrontAxleY = 0.7472,
                FrontWheelR = 0.2453,
                ExhaustTipX = 0.088,
                ExhaustTipY = 0.545
            },
            new BikeSkin
            {
                Name = "雅马哈 YZF-R1 #46 (高精赛道蓝)",
                ResourceName = "moto_yamaha_r1.png",
                RearWheelResource = "moto_yamaha_r1_wheel_rear.png",
                FrontWheelResource = "moto_yamaha_r1_wheel_front.png",
                AccentColor = Color.FromRgb(59, 130, 246),
                AntiGravGlow = Color.FromRgb(34, 211, 238),
                RearAxleX = 0.1560,
                RearAxleY = 0.7538,
                RearWheelR = 0.2425,
                FrontAxleX = 0.8429,
                FrontAxleY = 0.7519,
                FrontWheelR = 0.2406,
                ExhaustTipX = 0.102,
                ExhaustTipY = 0.538
            }
        };
    }

    public struct TrackSample
    {
        public double X;
        public double Y;
        public double Tx;
        public double Ty;
        public double Nx;
        public double Ny;
        public double AngleDeg;
        public bool IsCorner;
    }

    public enum ParticleKind
    {
        Smoke,
        Spark,
        SpeedLine
    }

    public class Particle
    {
        public ParticleKind Kind;
        public double X;
        public double Y;
        public double Vx;
        public double Vy;
        public double Life;
        public double MaxLife;
        public double Size;
        public Color Color;
    }

    [DataContract]
    public class PetConfig
    {
        [DataMember] public int PetKindIndex;
        [DataMember] public int SkinIndex;
        [DataMember] public int TrackModeIndex;
        [DataMember] public bool SoccerAutoLoop;
        [DataMember] public bool SoccerShowWall;
        [DataMember] public bool SoccerShowTrajectory;
        [DataMember] public double Scale;
        [DataMember] public double SpeedMultiplier;
        [DataMember] public double OffsetX;
        [DataMember] public double OffsetY;
        [DataMember] public bool IsPaused;
        [DataMember] public bool ShowTrackGuide;
        [DataMember] public bool FollowAntigravity;
        [DataMember] public bool HideWhenAntigravityInactive;
        [DataMember] public bool AutoDetectInputBox;
        [DataMember] public bool DisableClickThrough;

        // Anchored relative to the Antigravity window (in DIPs) when user calibrates
        [DataMember] public bool HasCalibratedAnchor;
        [DataMember] public double AnchorCenterXRatio;
        [DataMember] public double AnchorBottomMargin;
        [DataMember] public double AnchorWidth;
        [DataMember] public double AnchorHeight;
        [DataMember] public double AnchorCornerRadius;

        // Free screen track fallback
        [DataMember] public double FreeLeft;
        [DataMember] public double FreeTop;
        [DataMember] public double FreeWidth;
        [DataMember] public double FreeHeight;
        [DataMember] public double FreeCornerRadius;

        public PetConfig()
        {
            PetKindIndex = (int)PetKind.CR7FreeKick;
            SkinIndex = 0; // #53 Red/Blue MotoGP default!
            TrackModeIndex = (int)TrackMode.TopPatrol;
            SoccerAutoLoop = true;
            SoccerShowWall = true;
            SoccerShowTrajectory = true;
            Scale = 1.05;
            SpeedMultiplier = 1.0;
            OffsetX = 0.0;
            OffsetY = 0.0;
            IsPaused = false;
            ShowTrackGuide = false;
            FollowAntigravity = true;
            HideWhenAntigravityInactive = false;
            AutoDetectInputBox = true;

            HasCalibratedAnchor = false;
            AnchorCenterXRatio = 0.50;
            AnchorBottomMargin = 20.0;
            AnchorWidth = 720.0;
            AnchorHeight = 104.0;
            AnchorCornerRadius = 20.0;

            FreeLeft = 320.0;
            FreeTop = 580.0;
            FreeWidth = 680.0;
            FreeHeight = 104.0;
            FreeCornerRadius = 20.0;
        }

        public static string GetAppDataDir()
        {
            string dir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "AntigravityMotoPet");
            if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
            return dir;
        }

        private static string GetConfigPath()
        {
            return Path.Combine(GetAppDataDir(), "config.json");
        }

        public static PetConfig Load()
        {
            try
            {
                string path = GetConfigPath();
                if (File.Exists(path))
                {
                    using (FileStream fs = File.OpenRead(path))
                    {
                        DataContractJsonSerializer ser = new DataContractJsonSerializer(typeof(PetConfig));
                        PetConfig cfg = ser.ReadObject(fs) as PetConfig;
                        if (cfg != null)
                        {
                            if (cfg.SkinIndex < 0 || cfg.SkinIndex >= BikeSkin.Presets.Length) cfg.SkinIndex = 0;
                            if (cfg.Scale < 0.6 || cfg.Scale > 2.2) cfg.Scale = 1.05;
                            if (cfg.SpeedMultiplier < 0.3 || cfg.SpeedMultiplier > 2.5) cfg.SpeedMultiplier = 1.0;
                            if (cfg.AnchorWidth < 120) cfg.AnchorWidth = 720;
                            if (cfg.AnchorHeight < 40) cfg.AnchorHeight = 104;
                            if (cfg.FreeWidth < 120) cfg.FreeWidth = 680;
                            if (cfg.FreeHeight < 40) cfg.FreeHeight = 104;
                            return cfg;
                        }
                    }
                }
            }
            catch
            {
            }
            return new PetConfig();
        }

        public void Save()
        {
            try
            {
                string path = GetConfigPath();
                using (FileStream fs = File.Create(path))
                {
                    DataContractJsonSerializer ser = new DataContractJsonSerializer(typeof(PetConfig));
                    ser.WriteObject(fs, this);
                }
            }
            catch
            {
            }
        }
    }
}
