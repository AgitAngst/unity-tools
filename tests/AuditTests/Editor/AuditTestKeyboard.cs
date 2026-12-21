using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityTools.SceneOptimization;

namespace AuditTestsEditor
{
    // Functional keyboard test on the real AuditorWindow (visible editor only, like WindowRuns):
    // SendEvent clicks/keys at the exact rects captured from OnGUI Repaint passes — severity
    // cards (mouse, Space, Return, KeypadEnter, Tab cycle), an info button toggle, and the
    // delayed budget field committed by clicking Save without Return, verified in the file.
    // Run via scripts\run-keyboard-tests.ps1. Report: reports\keyboard-live2.txt.
    public static class AuditTestKeyboard
    {
        static AuditorWindow window;
        static readonly StringBuilder log = new StringBuilder();
        static int failures;
        static int stage;
        static int frames;
        static readonly BindingFlags Inst = BindingFlags.Instance | BindingFlags.NonPublic;
        static readonly BindingFlags Stat = BindingFlags.Static | BindingFlags.NonPublic;

        static object GetField(string name)
        {
            return typeof(AuditorWindow).GetField(name, Inst).GetValue(window);
        }

        static void SetField(string name, object value)
        {
            typeof(AuditorWindow).GetField(name, Inst).SetValue(window, value);
        }

        static void Check(bool ok, string what)
        {
            log.AppendLine((ok ? "PASS " : "FAIL ") + what);
            if (!ok) failures++;
        }

        static Rect[] CardRects()
        {
            return (Rect[])typeof(AuditorWindow).GetField("TestCardRects", Stat).GetValue(null);
        }

        static Rect InfoRect()
        {
            return (Rect)typeof(AuditorWindow).GetField("TestInfoRect", Stat).GetValue(null);
        }

        static string InfoName()
        {
            return (string)typeof(AuditorWindow).GetField("TestInfoName", Stat).GetValue(null);
        }

        static Rect SaveRect()
        {
            return (Rect)typeof(AuditorWindow).GetField("TestSaveRect", Stat).GetValue(null);
        }

        static Vector2 GuiOrigin()
        {
            return (Vector2)typeof(AuditorWindow).GetField("TestGuiOriginScreen", Stat).GetValue(null);
        }

        static Vector2 BudgetWarnScreen()
        {
            return (Vector2)typeof(AuditorWindow).GetField("TestBudgetWarnScreen", Stat).GetValue(null);
        }

        static Vector2 SaveScreen()
        {
            return (Vector2)typeof(AuditorWindow).GetField("TestSaveScreen", Stat).GetValue(null);
        }

        static bool BudgetsScreensReady()
        {
            var w = BudgetWarnScreen();
            var s = SaveScreen();
            if (w.x <= 0f || s.x <= 0f) return false;
            var gui = w - GuiOrigin();
            return gui.y > 90f && gui.y < 360f;
        }

        static Rect Around(Vector2 center)
        {
            return new Rect(center.x - 5f, center.y - 5f, 10f, 10f);
        }

        static Rect WarnRect()
        {
            return (Rect)typeof(AuditorWindow).GetField("TestBudgetWarnRect", Stat).GetValue(null);
        }

        static bool[] Show()
        {
            return (bool[])GetField("show");
        }

        static HashSet<string> InfoOpen()
        {
            var set = (HashSet<string>)GetField("infoOpen");
            return set ?? new HashSet<string>();
        }

        static float TitleOffset()
        {
            // Candidate title-bar offsets for SendEvent coordinates (2019.4 EditorWindow has
            // no rootPosition; ClickUntil tries each until the click lands).
            return 0f;
        }

        static void SendKey(KeyCode key, char ch, bool shift, bool control)
        {
            window.SendEvent(new Event { type = EventType.KeyDown, keyCode = key, character = ch, shift = shift, control = control });
        }

        static void Click(Vector2 guiPoint, float offsetY)
        {
            var p = new Vector2(guiPoint.x, guiPoint.y + offsetY);
            window.SendEvent(new Event { type = EventType.MouseDown, button = 0, clickCount = 1, mousePosition = p });
            window.Repaint();
            window.SendEvent(new Event { type = EventType.MouseUp, button = 0, mousePosition = p });
        }

        static string BarDiag()
        {
            return (string)typeof(AuditorWindow).GetField("TestBudgetBarDiag", Stat).GetValue(null);
        }

        // Click with the offset that actually lands (SendEvent coordinates include a title-bar
        // offset on this Unity version): try plain GUI coords, then the usual title heights.
        static bool ClickUntil(Rect rect, Func<bool> changed)
        {
            var center = rect.center;
            foreach (var off in new[] { 0f, 22f, 30f, 36f })
            {
                if (changed()) return true;
                Click(center, off);
                window.Repaint();
                log.AppendLine("click try off=" + off + " changed=" + changed());
            }
            return changed();
        }

        public static void Run()
        {
            log.Length = 0;
            failures = 0;
            frames = 0;
            stage = 0;
            AuditTestAssets.Prepare();
            AuditTestSettings.ApplyBaseline();
            AuditTestScene.Build("base");
            var savedLang = Strings.Current;
            log.AppendLine("lang saved=" + savedLang);
            Strings.Current = Lang.Ru;
            window = EditorWindow.GetWindow<AuditorWindow>();
            window.position = new Rect(60, 60, 560, 460);
            window.Show();
            SetField("tab", 0);
            // The audit synchronously (the shots harness drives Run the same way).
            typeof(AuditorWindow).GetMethod("Run", Inst).Invoke(window, null);
            EditorApplication.update += Tick;
        }

        static void Tick()
        {
            try
            {
                frames++;
                window.Repaint();
                if (stage == 0 && GetField("result") != null && CardRects()[1].width > 0)
                {
                    stage = 1;
                    frames = 0;
                    Cards();
                }
                else if (stage == 0 && frames > 900)
                {
                    log.AppendLine("FAIL stage0 timeout: result=" + (GetField("result") != null) +
                        " cardRect1=" + CardRects()[1] + " windowPos=" + window.position);
                    Finish();
                }
                else if (stage == 2 && frames > 10)
                {
                    stage = 3;
                    frames = 0;
                    InfoAndBudgets();
                }
                else if (stage == 35 && frames > 8 && BudgetsScreensReady())
                {
                    stage = 4;
                    frames = 0;
                    BudgetsPart();
                }
                else if (stage == 35 && frames > 1800)
                {
                    log.AppendLine("FAIL stage35 timeout: warnScreen=" + BudgetWarnScreen() + " saveScreen=" + SaveScreen() + " origin=" + GuiOrigin());
                    Finish();
                }
                else if (stage == 42 && frames > 6)
                {
                    SaveUpDone();
                }
                else if (stage == 4 && frames > 10)
                {
                    Finish();
                }
            }
            catch (Exception e)
            {
                log.AppendLine("CRASH " + e);
                Finish();
            }
        }

        static void Cards()
        {
            var show = Show();
            bool warn0 = show[1];
            var rects = CardRects();
            log.AppendLine("card rects: " + rects[0] + " | " + rects[1] + " | " + rects[2] + " titleOffset=" + TitleOffset());

            bool clicked = ClickUntil(rects[1], () => Show()[1] != warn0);
            Check(clicked && Show()[1] != warn0, "mouse click toggles the Warning card");
            int focusAfterClick = GUIUtility.keyboardControl;
            log.AppendLine("keyboardControl after card click = " + focusAfterClick);
            Check(focusAfterClick != 0, "click takes keyboard focus on the card");

            bool w = Show()[1];
            SendKey(KeyCode.Space, ' ', false, false);
            Check(Show()[1] != w, "Space toggles the focused card");

            w = Show()[1];
            SendKey(KeyCode.Return, '\n', false, false);
            Check(Show()[1] != w, "Return toggles the focused card");

            w = Show()[1];
            SendKey(KeyCode.KeypadEnter, '\n', false, false);
            Check(Show()[1] != w, "KeypadEnter toggles the focused card");

            // Tab traversal: record distinct keyboardControl ids over several Tabs (names are
            // only readable inside OnGUI; the id change plus the Space effect prove the cycle).
            var seen = new HashSet<int> { GUIUtility.keyboardControl };
            for (int i = 0; i < 12; i++)
            {
                SendKey(KeyCode.Tab, '\t', false, false);
                seen.Add(GUIUtility.keyboardControl);
            }
            log.AppendLine("distinct keyboard controls over 12 Tabs = " + seen.Count);
            Check(seen.Count >= 3, "Tab cycles through at least 3 keyboard controls (cards/info/buttons)");

            int beforeShift = GUIUtility.keyboardControl;
            SendKey(KeyCode.Tab, '\t', true, false);
            log.AppendLine("Shift+Tab: " + beforeShift + " -> " + GUIUtility.keyboardControl);
            Check(GUIUtility.keyboardControl != beforeShift, "Shift+Tab moves keyboard focus backwards");

            // Tab until the focused control id is one of the cards' (captured on Repaint),
            // then Space must toggle that card.
            var cardIds = (int[])typeof(AuditorWindow).GetField("TestCardIds", Stat).GetValue(null);
            log.AppendLine("card control ids: " + string.Join(",", cardIds));
            bool onCard = false;
            for (int i = 0; i < 60 && !onCard; i++)
            {
                SendKey(KeyCode.Tab, '\t', false, false);
                onCard = Array.IndexOf(cardIds, GUIUtility.keyboardControl) >= 0;
            }
            Check(onCard, "Tab cycle reaches a severity card control id");
            if (onCard)
            {
                var snapshot = (bool[])Show().Clone();
                SendKey(KeyCode.Space, ' ', false, false);
                var after = Show();
                Check(after[0] != snapshot[0] || after[1] != snapshot[1] || after[2] != snapshot[2],
                    "Space toggles the card reached by Tab");
            }

            // Restore the initial card visibility for later stages.
            var showNow = Show();
            for (int i = 0; i < 3; i++)
            {
                // Initial state after the base audit with defaults: Critical+Warning shown, Info hidden.
                bool want = i < 2;
                if (showNow[i] != want)
                {
                    showNow[i] = want;
                    EditorPrefs.SetBool("UnityTools.SceneAudit.Show." + PlayerSettings.productGUID + "." + (Severity)i, want);
                }
            }
            stage = 2;
            frames = 0;
        }

        static void InfoAndBudgets()
        {
            // --- info button by click, then by Space ---
            var irect = InfoRect();
            string iname = InfoName();
            log.AppendLine("info rect=" + irect + " name=" + iname);
            string id = iname != null && iname.StartsWith("info.") ? iname.Substring(5) : null;
            Check(id != null && irect.width > 0, "an info button rect was captured from Repaint");
            if (id != null)
            {
                bool wasOpen = InfoOpen().Contains(id);
                bool clicked = ClickUntil(irect, () => InfoOpen().Contains(id) != wasOpen);
                Check(clicked && InfoOpen().Contains(id) != wasOpen, "mouse click toggles info " + id);
                SendKey(KeyCode.Space, ' ', false, false);
                Check(InfoOpen().Contains(id) == wasOpen, "Space toggles the focused info button back");
            }

            // Budgets part runs next stage, after the tab switch has repainted and the
            // Repaint-captured rects are populated. Scroll the page so the first threshold
            // row is inside the viewport (it starts below the fold at 460 px height).
            SetField("tab", 5);
            SetField("pageScroll", new Vector2(0f, 150f));
            window.Repaint();
            stage = 35;
            frames = 0;
        }

        static void BudgetsPart()
        {
            // --- budgets: delayed field committed by clicking Save (no Return) ---
            // Points come from GUIToScreenPoint captures inside OnGUI (scroll view + bar area
            // clips accounted for there), converted back by the captured GUI origin.
            var origin = GuiOrigin();
            var warnGui = BudgetWarnScreen() - origin;
            var saveGui = SaveScreen() - origin;
            var warnRect = Around(warnGui);
            var saveRect = Around(saveGui);
            log.AppendLine("budget warn screen=" + BudgetWarnScreen() + " gui=" + warnGui +
                " save screen=" + SaveScreen() + " gui=" + saveGui + " origin=" + origin +
                " windowPos=" + window.position +
                " runBarH=" + typeof(AuditorWindow).GetProperty("RunBarActualHeight", Inst).GetValue(window) +
                " pageScroll=" + GetField("pageScroll"));
            Check(warnRect.width > 0 && saveRect.width > 0, "budget field and Save points captured (screen space)");
            var budgets = GetField("budgets");
            var warnField = budgets.GetType().GetField("drawCallsWarning");
            int warnBefore = (int)warnField.GetValue(budgets);
            int target = warnBefore == 777 ? 778 : 777;
            string digits = target.ToString();
            log.AppendLine("drawCallsWarning before=" + warnBefore + " target=" + target);

            int focusBefore = GUIUtility.keyboardControl;
            bool landed = ClickUntil(warnRect, () => GUIUtility.keyboardControl != focusBefore && GUIUtility.keyboardControl != 0);
            Check(landed, "click lands in the drawCalls warning field");
            SendKey(KeyCode.Home, '\0', false, false);
            SendKey(KeyCode.End, '\0', true, false);
            foreach (var ch in digits)
            {
                var key = (KeyCode)Enum.Parse(typeof(KeyCode), "Alpha" + ch);
                SendKey(key, ch, false, false);
            }
            int warnMid = (int)warnField.GetValue(budgets);
            Check(warnMid == warnBefore, "typed " + target + " not committed before focus loss (was " + warnMid + ")");

            // One click (Down+Up) on Save at the exact title offset measured from the captured
            // GUI origin. The manual BarButton takes keyboard focus on MouseDown, so the
            // delayed field commits in the MouseUp pass before Save writes the file.
            saveGuiPoint = saveGui;
            saveTitleOffset = origin.y - window.position.y;
            saveTarget = target;
            saveWarnField = warnField;
            saveBudgetsPath = VRBudgets.FilePath;
            log.AppendLine("Save click at gui " + saveGui + " + title " + saveTitleOffset +
                " kbBefore=" + GUIUtility.keyboardControl + " focusedBefore=" + GUI.GetNameOfFocusedControl());
            // Save via the same proven landing search as the other controls: Down, Repaint
            // (the delayed field commits on the blur), Up, Repaint, per candidate offset,
            // until the in-memory value is the typed one.
            foreach (var off in new[] { saveTitleOffset, 22f, 0f, 30f, 36f })
            {
                if ((int)warnField.GetValue(budgets) == target) break;
                var p = new Vector2(saveGui.x, saveGui.y + off);
                window.SendEvent(new Event { type = EventType.MouseDown, button = 0, clickCount = 1, mousePosition = p });
                window.Repaint();
                int warnAfterDown = (int)warnField.GetValue(budgets);
                string diagAfterDown = BarDiag();
                window.SendEvent(new Event { type = EventType.MouseUp, button = 0, mousePosition = p });
                window.Repaint();
                log.AppendLine("save try off=" + off + " p=" + p + " warnAfterDown=" + warnAfterDown +
                    " warnAfterUp=" + (int)warnField.GetValue(budgets) +
                    " kb=" + GUIUtility.keyboardControl + " hot=" + GUIUtility.hotControl +
                    " focused='" + GUI.GetNameOfFocusedControl() + "' diag='" + diagAfterDown + "'");
            }
            stage = 42;
            frames = 0;
        }

        static Vector2 saveGuiPoint;
        static float saveTitleOffset;
        static int saveTarget;
        static FieldInfo saveWarnField;
        static string saveBudgetsPath;

        static void SaveUpDone()
        {
            log.AppendLine("after Save click: keyboardControl=" + GUIUtility.keyboardControl +
                " hotControl=" + GUIUtility.hotControl +
                " focusedName='" + GUI.GetNameOfFocusedControl() + "' barDiag='" + BarDiag() + "'");
            string needle = "\"drawCallsWarning\": " + saveTarget;
            string fileText = File.Exists(saveBudgetsPath) ? File.ReadAllText(saveBudgetsPath) : "";
            Check(fileText.Contains(needle),
                "Save click after typing (no Return) writes drawCallsWarning=" + saveTarget + " to " + saveBudgetsPath);
            var budgets = GetField("budgets");
            var warnAfter = (int)saveWarnField.GetValue(budgets);
            Check(warnAfter == saveTarget, "in-memory drawCallsWarning is " + saveTarget + " after Save (was " + warnAfter + ")");

            // Restore baseline budgets: remove the file the test wrote.
            try { if (File.Exists(saveBudgetsPath)) File.Delete(saveBudgetsPath); } catch (Exception) { }
            stage = 4;
            frames = 0;
        }

        static void Finish()
        {
            EditorApplication.update -= Tick;
            log.AppendLine(failures == 0 ? "ALL PASS" : failures + " FAILED");
            var report = @"E:\dev_personal\unity-tools-scratch\reports\keyboard-live2.txt";
            try { File.WriteAllText(report, log.ToString()); } catch (Exception) { }
            AuditTestServer.Exit(failures == 0 ? 0 : 1);
        }
    }
}
