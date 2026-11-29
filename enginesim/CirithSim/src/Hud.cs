using System;
using System.IO;
using System.Linq;
using System.Reflection;
using Path = System.IO.Path;
using TaleWorlds.Engine;
using TaleWorlds.GauntletUI;
using TaleWorlds.GauntletUI.BaseTypes;
using TaleWorlds.Library;
using TaleWorlds.MountAndBlade;
using TaleWorlds.TwoDimension;

namespace CirithSim
{
    // Desktop-only HUD swap: while the player wears her armor, the default hero health bar (circle + red bar, bottom right) is hidden and her own bar (portrait + HP diamond + ornate frame) is drawn in its place,
    // same footprint, animated (smoothed fill, lagging damage trail, shimmer, low-health pulse). The widgets are created inside the game's own AgentStatus movie, next to the default HeroHealthWidget, so they share its layer / scaling / visibility.
    // Art: ModuleData/hud/cirith_hp_frame.png + cirith_hp_fill.png (+ cirith_hp_layout.txt), made by enginesim/mk_hud.py.
    public class CirithHud
    {
        Widget hero, parent, root; ImageWidget frame, fillW, trailW, trackW; bool built, failed, wasArmored; float shown = 1f, trail = 1f, hold, clock, lastHp = -1f, flash; string dbg = "";
        float aspect = 5.064f, tx0 = 0.1127f, ty0 = 0.730f, tx1 = 0.941f, ty1 = 0.820f; Sprite sFrame, sFill, sTrack; static bool logged; int tickN;
        const float WU = 515f;   // frame width in layout units (0.8333 px per unit at 1600x900 -> ~330 px: the art is a long thin bar, so it is drawn ~1.35x the default footprint to keep the bar readable)
        public string Debug => dbg;
        static bool hideLogged; static void HideHero(Widget w, bool hide) { try { var p = w.GetType().GetProperty("ShowHealthBar"); if (p != null) p.SetValue(w, !hide); } catch (Exception e) { if (!hideLogged) { hideLogged = true; SimSubModule.L("hud: ShowHealthBar set failed " + e.Message); } } try { w.IsHidden = hide; } catch { } w.IsVisible = !hide; try { w.SetGlobalAlphaRecursively(hide ? 0f : 1f); } catch { } }
        static Sprite MakeSprite(string path)
        {
            TaleWorlds.Engine.Texture tex = null;
            try { tex = TaleWorlds.Engine.Texture.LoadTextureFromPath(Path.GetFileName(path), Path.GetDirectoryName(path)); SimSubModule.L("hud: LoadTextureFromPath " + Path.GetFileName(path) + " -> " + (tex == null ? "null" : tex.Width + "x" + tex.Height + " valid=" + tex.IsValid)); } catch (Exception le) { SimSubModule.L("hud: LoadTextureFromPath failed " + le.Message); }
            if (tex != null && !tex.IsValid) tex = null;
            var raw = File.ReadAllBytes(path.Replace(".png", ".rgba")); int rw = BitConverter.ToInt32(raw, 0), rh = BitConverter.ToInt32(raw, 4); var px = new byte[raw.Length - 8]; Buffer.BlockCopy(raw, 8, px, 0, px.Length);
            if (tex == null) tex = TaleWorlds.Engine.Texture.CreateFromByteArray(px, rw, rh); if (tex == null) throw new Exception("CreateFromByteArray returned null for " + path);
            var et = new TaleWorlds.Engine.GauntletUI.EngineTexture(tex); var tt = new TaleWorlds.TwoDimension.Texture(et);
            var sft = typeof(Widget).Assembly.GetType("TaleWorlds.GauntletUI.BaseTypes.SpriteFromTexture"); var ctor = sft.GetConstructors(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic).First(); var ps = ctor.GetParameters(); if (!logged) SimSubModule.L("hud: SpriteFromTexture ctor " + string.Join(", ", ps.Select(q => q.ParameterType.Name + " " + q.Name)) + "; texture " + tex.Width + "x" + tex.Height);
            var args = ps.Select(p => p.ParameterType == typeof(TaleWorlds.TwoDimension.Texture) ? (object)tt : p.ParameterType == typeof(int) ? (object)(p.Name.ToLower().Contains("height") ? ((TaleWorlds.TwoDimension.ITexture)et).Height : ((TaleWorlds.TwoDimension.ITexture)et).Width) : null).ToArray();
            return (Sprite)ctor.Invoke(args);
        }
        Widget Find(Widget w, Func<Widget, bool> pred, int d = 0) { if (w == null || d > 14) return null; if (pred(w)) return w; foreach (var c in w.Children) { var r = Find(c, pred, d + 1); if (r != null) return r; } return null; }
        bool Build(TaleWorlds.Engine.GauntletUI.GauntletLayer lay)
        {
            try
            {
                var root0 = lay.UIContext.Root; hero = Find(root0, w => w.Id == "HeroHealthWidget"); if (hero == null) return false;
                parent = hero.ParentWidget; var dir = Path.Combine(Path.GetDirectoryName(SimSubModule.LogPath), "ModuleData", "hud");
                try { var l = File.ReadAllLines(Path.Combine(dir, "cirith_hp_layout.txt")); aspect = float.Parse(l[0].Split(' ')[1], System.Globalization.CultureInfo.InvariantCulture); var t = l[1].Split(' '); tx0 = F(t[1]); ty0 = F(t[2]); tx1 = F(t[3]); ty1 = F(t[4]); } catch { }
                sFrame = MakeSprite(Path.Combine(dir, "cirith_hp_frame.png")); sFill = MakeSprite(Path.Combine(dir, "cirith_hp_fill.png")); sTrack = MakeSprite(Path.Combine(dir, "cirith_hp_track.png"));
                var ctx = lay.UIContext;
                root = new Widget(ctx) { ParentWidget = parent, WidthSizePolicy = SizePolicy.Fixed, HeightSizePolicy = SizePolicy.Fixed };
                // size: same footprint as the default (HUD column width 263 px ~ 219 units): frame width = 219 units, height from the art aspect; bottom/right aligned like the default bar
                float wUnits = WU, hUnits = wUnits / aspect; root.SuggestedWidth = wUnits; root.SuggestedHeight = hUnits;
                root.HorizontalAlignment = hero.HorizontalAlignment; root.VerticalAlignment = hero.VerticalAlignment; root.MarginRight = hero.MarginRight; root.MarginBottom = hero.MarginBottom + 2f; root.MarginLeft = hero.MarginLeft; root.MarginTop = hero.MarginTop;
                float tw = (tx1 - tx0) * wUnits, th = (ty1 - ty0) * hUnits;
                frame = new ImageWidget(ctx) { ParentWidget = root, WidthSizePolicy = SizePolicy.Fixed, HeightSizePolicy = SizePolicy.Fixed, SuggestedWidth = wUnits, SuggestedHeight = hUnits, Sprite = sFrame };
                trackW = new ImageWidget(ctx) { ParentWidget = root, WidthSizePolicy = SizePolicy.Fixed, HeightSizePolicy = SizePolicy.Fixed, SuggestedWidth = tw, SuggestedHeight = th, MarginLeft = tx0 * wUnits, MarginTop = ty0 * hUnits, Sprite = sTrack, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
                trailW = new ImageWidget(ctx) { ParentWidget = root, WidthSizePolicy = SizePolicy.Fixed, HeightSizePolicy = SizePolicy.Fixed, SuggestedWidth = tw, SuggestedHeight = th, MarginLeft = tx0 * wUnits, MarginTop = ty0 * hUnits, Sprite = sFill, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, AlphaFactor = 0.45f };
                fillW = new ImageWidget(ctx) { ParentWidget = root, WidthSizePolicy = SizePolicy.Fixed, HeightSizePolicy = SizePolicy.Fixed, SuggestedWidth = tw, SuggestedHeight = th, MarginLeft = tx0 * wUnits, MarginTop = ty0 * hUnits, Sprite = sFill, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
                // z-order: track fill under the frame's ornaments is not needed (the frame is mostly transparent outside the bar), but the frame must stay on top of the fill
                frame.ParentWidget = null; frame.ParentWidget = root;
                if (Environment.GetEnvironmentVariable("CIRITH_HUDTEST") == "1") { trackW.Sprite = sFrame; trackW.SuggestedHeight = th * 6; trackW.AlphaFactor = 1f; }
                if (Environment.GetEnvironmentVariable("CIRITH_HUDTEST") == "2") { trackW.SuggestedHeight = th * 6; trackW.AlphaFactor = 1f; fillW.Sprite = sFrame; fillW.MarginTop = ty0 * hUnits - 60f; fillW.SuggestedHeight = th * 6; }
                built = true; if (!logged) { logged = true; SimSubModule.L($"hud: built (root {wUnits:0}x{hUnits:0} units, track {tw:0}x{th:0}); default hero health widget margins R{hero.MarginRight} B{hero.MarginBottom} align {hero.HorizontalAlignment}/{hero.VerticalAlignment}"); }
                return true;
            }
            catch (Exception e) { failed = true; dbg = "build failed: " + e.GetType().Name + " " + e.Message; SimSubModule.L("hud: " + dbg + " | " + e.StackTrace?.Split('\n').FirstOrDefault()); return false; }
        }
        static float F(string s) { return float.Parse(s, System.Globalization.CultureInfo.InvariantCulture); }
        public void Tick(Agent me, float dt, bool armored)
        {
            try
            {
                if (failed || CirithVR.Active) return;
                var ag = Mission.Current?.GetMissionBehavior<TaleWorlds.MountAndBlade.GauntletUI.Mission.MissionGauntletAgentStatus>(); if (ag == null) return;
                var fld = typeof(TaleWorlds.MountAndBlade.GauntletUI.Mission.MissionGauntletAgentStatus).GetField("_gauntletLayer", BindingFlags.NonPublic | BindingFlags.Instance);
                var lay = fld?.GetValue(ag) as TaleWorlds.Engine.GauntletUI.GauntletLayer; if (lay == null) return;
                if (hero == null || !built) { if (!armored) return; if (!Build(lay)) return; }
                bool show = armored && me != null && me.IsActive();
                if (show != wasArmored) { wasArmored = show; SimSubModule.L("hud: " + (show ? "custom health bar ON" : "default health bar restored")); }
                if (!show) { if (root != null) root.IsVisible = false; if (hero != null) HideHero(hero, false); return; }
                HideHero(hero, true); root.IsVisible = true; clock += dt;
                float hp = Math.Max(0f, Math.Min(1f, me.Health / Math.Max(me.HealthLimit, 1f)));
                if (lastHp >= 0f && hp < lastHp - 0.002f) { flash = 1f; hold = 0.45f; }              // took damage: flash + the trail waits, then drains
                lastHp = hp; flash = Math.Max(0f, flash - dt * 2.5f);
                shown += (hp - shown) * Math.Min(1f, dt * 7f);                                         // smooth fill
                if (trail < shown) trail = shown;
                if (hold > 0f) hold -= dt; else trail = Math.Max(shown, trail - dt * 0.30f);             // damage trail drains after a short hold
                float full = (tx1 - tx0) * WU;
                fillW.SuggestedWidth = Math.Max(1f, full * shown); trailW.SuggestedWidth = Math.Max(1f, full * trail);
                float shimmer = 0.94f + 0.06f * (float)Math.Sin(clock * 2.2f); float low = hp < 0.3f ? 0.5f + 0.5f * (float)Math.Sin(clock * 6f) : 0f;
                fillW.AlphaFactor = Math.Min(1f, shimmer + flash * 0.3f); frame.AlphaFactor = 1f; trailW.AlphaFactor = 0.35f + 0.25f * low;
                try { fillW.ColorFactor = 1f + 0.25f * flash + 0.35f * low; } catch { }
                dbg = $"hp={hp:0.00} shown={shown:0.00} trail={trail:0.00} flash={flash:0.00}"; if ((tickN++ % 120) == 0) SimSubModule.L("hud: " + dbg + $" fillW={fillW.SuggestedWidth:0.0} size={fillW.Size.X:0}");
            }
            catch (Exception e) { if (!failed) { failed = true; dbg = "tick failed: " + e.GetType().Name + " " + e.Message; SimSubModule.L("hud: " + dbg + " | " + e.StackTrace?.Split('\n').FirstOrDefault()); } }
        }
    }
}
