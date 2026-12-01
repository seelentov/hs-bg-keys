// HSKeys: keyboard controls for Hearthstone Battlegrounds (a port of the controls of a private card-game prototype).
// Every action goes through the same calls the game uses for clicks and drags
// (InputManager.DoNetworkResponse, hover-target options for buy/sell), so the server sees normal input.
//
//   Space        hovered card: Tavern -> buy, hand minion -> right end of the warband, spell -> cast, warband -> sell
//   Shift+Space  hovered Magnetic hand minion: pick a Mech with 1-8 / E (without a Mech: like Space)
//   S            hovered hand minion: play (Choose One / target first) and sell right after; warband: sell
//   E            target / option under the mouse (= click); in the Tavern: activate the hovered warband minion
//   R / F / Q    refresh / freeze / upgrade the Tavern
//   1-8          hero pick, Discover, Choose One option, target (warband left to right), Mech for Magnetic
//   Esc          cancel (the game's own Esc)
using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;

namespace HSKeys
{
    [BepInPlugin("hskeys.battlegrounds", "HSKeys", "0.1.1")]
    public class Plugin : BaseUnityPlugin
    {
        const float QuickSellDelay = 0.23f;   // delay between landing and selling (S)
        const float SellTimeout = 3f;         // give up if the server never offers the sell

        internal static ManualLogSource Log;

        int sellAfterId;                                                // S: hand minion waiting to land on the board
        readonly Dictionary<int, float> sellQueue = new Dictionary<int, float>();   // landed minion -> sell at
        readonly Dictionary<int, float> sellGiveUp = new Dictionary<int, float>();
        int magnetId;                                                   // Shift+Space: waiting for a Mech
        int heroConfirmId;                                              // hero picked, confirm once it is selected
        float heroConfirmUntil;
        GameState loggedFor;

        // overlay: controls panel + key numbers over cards
        bool inGame;
        readonly List<(Card card, int key, Color color)> numbers = new List<(Card, int, Color)>();
        readonly List<(Card card, string key)> keyLabels = new List<(Card, string)>();   // R / F / Q over the Tavern buttons
        static readonly Color ValidColor = new Color(0.75f, 0.95f, 1f, 1f);
        static readonly Color HoverColor = new Color(1f, 0.85f, 0.3f, 1f);
        static readonly Color InvalidColor = new Color(0.3f, 0.3f, 0.3f, 0.75f);
        GUIStyle panelStyle, numberStyle;
        Texture2D dark;

        void Awake()
        {
            Log = Logger;
            Log.LogInfo("HSKeys loaded");
        }

        void Update()
        {
            var gs = GameState.Get();
            var im = InputManager.Get();
            if (gs == null || im == null || GameMgr.Get() == null || !GameMgr.Get().IsBattlegrounds() || !im.PermitDecisionMakingInput())
            {
                Reset();
                inGame = gs != null && GameMgr.Get() != null && GameMgr.Get().IsBattlegrounds();   // spectating: panel only
                numbers.Clear();
                keyLabels.Clear();
                return;
            }
            inGame = true;
            try
            {
                Tick(gs, im);
                UpdateNumbers(gs, im);
            }
            catch (Exception e) { Log.LogError(e); }
        }

        // ---------- overlay ----------

        // Key numbers: while a target is chosen, 1-8 over every warband minion (grey where it can't be picked);
        // while a card is chosen (Choose One, Discover, hero pick), 1-N over the cards.
        void UpdateNumbers(GameState gs, InputManager im)
        {
            numbers.Clear();
            keyLabels.Clear();
            var over = im.GetMousedOverCard();
            void Add(Card c, int key, bool valid) { if (c != null) numbers.Add((c, key, c == over ? HoverColor : valid ? ValidColor : InvalidColor)); }

            if (gs.IsMulliganManagerActive())
            {
                var heroes = MulliganManager.Get() != null ? Traverse.Create(MulliganManager.Get()).Field("m_startingCards").GetValue<List<Card>>() : null;
                if (heroes != null) for (int i = 0; i < heroes.Count && i < 8; i++) Add(heroes[i], i + 1, true);
                return;
            }
            var board = Board(Player.Side.FRIENDLY);
            if (magnetId != 0)
            {
                for (int i = 0; i < board.Count && i < 8; i++) Add(board[i].GetCard(), i + 1, board[i].HasRace(TAG_RACE.MECHANICAL) && !sellQueue.ContainsKey(board[i].GetEntityId()));
                return;
            }
            switch (gs.GetResponseMode())
            {
                case GameState.ResponseMode.CHOICE:
                    if (ChoiceCardMgr.Get() != null && ChoiceCardMgr.Get().IsFriendlyShopChoice()) return;
                    var choices = gs.GetFriendlyEntityChoices()?.Entities;
                    if (choices != null) for (int i = 0; i < choices.Count && i < 8; i++) Add(gs.GetEntity(choices[i])?.GetCard(), i + 1, true);
                    return;
                case GameState.ResponseMode.SUB_OPTION:
                    var subs = gs.GetSelectedNetworkOption()?.Subs;
                    if (subs != null) for (int i = 0; i < subs.Count && i < 8; i++) Add(gs.GetEntity(subs[i].ID)?.GetCard(), i + 1, true);
                    return;
                case GameState.ResponseMode.OPTION_TARGET:
                    var sub = gs.GetSelectedNetworkSubOption();
                    if (sub != null) for (int i = 0; i < board.Count && i < 8; i++)
                        Add(board[i].GetCard(), i + 1, sub.IsValidTarget(board[i].GetEntityId()) && !sellQueue.ContainsKey(board[i].GetEntityId()));
                    return;
                case GameState.ResponseMode.OPTION:   // Tavern: the buttons are on screen
                    foreach (var b in Buttons(gs))
                    {
                        var key = ButtonKeys.FirstOrDefault(k => b.GetCardId().IndexOf(k.idPart, StringComparison.OrdinalIgnoreCase) >= 0).key;
                        var c = b.GetCard();
                        if (key != null && c != null && c.GetActor() != null && c.GetActor().IsShown()) keyLabels.Add((c, key));
                    }
                    return;
            }
        }

        static readonly (string idPart, string key)[] ButtonKeys = { ("Reroll", "R"), ("Lock", "F"), ("TechUp", "Q") };

        void OnGUI()
        {
            if (!inGame || Event.current.type != EventType.Repaint) return;
            float scale = Screen.height / 1080f;
            if (dark == null)
            {
                dark = new Texture2D(1, 1);
                dark.SetPixel(0, 0, new Color(0f, 0f, 0f, 0.6f));
                dark.Apply();
            }
            panelStyle ??= new GUIStyle(GUI.skin.box) { alignment = TextAnchor.UpperLeft, wordWrap = false };
            panelStyle.normal.background = dark;
            panelStyle.normal.textColor = Color.white;
            panelStyle.fontSize = Mathf.RoundToInt(15 * scale);
            panelStyle.padding = new RectOffset(Mathf.RoundToInt(10 * scale), Mathf.RoundToInt(10 * scale), Mathf.RoundToInt(8 * scale), Mathf.RoundToInt(8 * scale));

            var text = new GUIContent(Controls());
            var size = panelStyle.CalcSize(text);
            GUI.Box(new Rect(Screen.width - size.x - 12 * scale, 12 * scale, size.x, size.y), text, panelStyle);

            var cam = Camera.main;
            if (cam == null) return;
            numberStyle ??= new GUIStyle(GUI.skin.box) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold };
            numberStyle.normal.background = dark;

            // key badge just above each Tavern button
            numberStyle.fontSize = Mathf.RoundToInt(22 * scale);
            numberStyle.normal.textColor = HoverColor;
            float k = 34 * scale;
            foreach (var (card, key) in keyLabels)
            {
                if (card == null) continue;
                var p = cam.WorldToScreenPoint(card.transform.position);
                if (p.z < 0) continue;
                GUI.Box(new Rect(p.x - k / 2, Screen.height - p.y - Screen.height * 0.06f - k / 2, k, k), key, numberStyle);
            }

            numberStyle.fontSize = Mathf.RoundToInt(30 * scale);
            float d = 46 * scale;
            foreach (var (card, key, color) in numbers)
            {
                if (card == null) continue;
                var p = cam.WorldToScreenPoint(card.transform.position);
                if (p.z < 0) continue;
                numberStyle.normal.textColor = color;
                // above the card: GUI y runs down, screen y runs up
                GUI.Box(new Rect(p.x - d / 2, Screen.height - p.y - Screen.height * 0.12f - d / 2, d, d), key.ToString(), numberStyle);
            }
        }

        // controls panel, plus the HSFast speed keys
        static string Controls() => Russian()
            ? "[ Управление с клавиатуры ]\nПробел — купить / разыграть / каст / продать\nS — разыграть и продать\nR — обновить\nF — заморозить\nQ — улучшить таверну\nE — активировать\nF2 / F3 — скорость\n" +
              "\n[ Таверна ]\nПробел — купить\n\n[ Рука ]\nПробел — разыграть / применить\nShift+Пробел — примагнитить\nS — разыграть и продать\n" +
              "\n[ Отряд ]\nПробел / S — продать\n\n[ Цели и выбор ]\n1–8 — выбрать\nEsc — отмена"
            : "[ Keyboard controls ]\nSpace — buy / play / cast / sell\nS — play and sell\nR — roll\nF — freeze\nQ — upgrade the Tavern\nE — activate\nF2 / F3 — speed\n" +
              "\n[ Tavern ]\nSpace — buy\n\n[ Hand ]\nSpace — play / cast\nShift+Space — Magnetize onto a Mech\nS — play and sell\n" +
              "\n[ Warband ]\nSpace / S — sell\n\n[ Targets and choices ]\n1-8 — choose\nEsc — cancel";

        void Reset()
        {
            sellAfterId = magnetId = heroConfirmId = 0;
            sellQueue.Clear();
            sellGiveUp.Clear();
        }

        void Tick(GameState gs, InputManager im)
        {
            if (loggedFor != gs && Buttons(gs).Any()) { loggedFor = gs; LogButtons(gs); }   // once per game, when the Tavern is up
            TrackSells(gs);

            if (gs.IsMulliganManagerActive())
            {
                HeroPick(gs, im);
                return;
            }

            var hovered = im.GetMousedOverCard() != null ? im.GetMousedOverCard().GetEntity() : null;
            int digit = Digit();
            bool space = Input.GetKeyDown(KeyCode.Space);
            bool shift = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
            bool e = Input.GetKeyDown(KeyCode.E);

            if (magnetId != 0)
            {
                MagnetSelect(gs, im, hovered, digit, e);
                return;
            }

            switch (gs.GetResponseMode())
            {
                case GameState.ResponseMode.CHOICE:
                    if (ChoiceCardMgr.Get() != null && ChoiceCardMgr.Get().IsFriendlyShopChoice()) break;
                    var choices = gs.GetFriendlyEntityChoices()?.Entities;
                    if (choices == null) break;
                    if (digit > 0 && digit <= choices.Count) im.DoNetworkResponse(gs.GetEntity(choices[digit - 1]));
                    else if ((space || e) && hovered != null && choices.Contains(hovered.GetEntityId())) im.DoNetworkResponse(hovered);
                    return;

                case GameState.ResponseMode.SUB_OPTION:   // Choose One
                    var subs = gs.GetSelectedNetworkOption()?.Subs;
                    if (subs == null) break;
                    if (digit > 0 && digit <= subs.Count) im.HandleClickOnSubOption(gs.GetEntity(subs[digit - 1].ID));
                    else if (digit > 0) Fail("Not an option", "Так нельзя");
                    else if ((space || e) && hovered != null && subs.Any(s => s.ID == hovered.GetEntityId())) im.HandleClickOnSubOption(hovered);
                    return;

                case GameState.ResponseMode.OPTION_TARGET:
                    var sub = gs.GetSelectedNetworkSubOption();
                    if (sub == null) break;
                    if (digit > 0)
                    {
                        var board = Board(Player.Side.FRIENDLY);
                        var t = digit <= board.Count ? board[digit - 1] : null;
                        if (t != null && sub.IsValidTarget(t.GetEntityId()) && !sellQueue.ContainsKey(t.GetEntityId())) im.DoNetworkResponse(t);
                        else Fail("Not a valid target", "Неподходящая цель");
                    }
                    else if (e && hovered != null && sub.IsValidTarget(hovered.GetEntityId()) && !sellQueue.ContainsKey(hovered.GetEntityId()))
                        im.DoNetworkResponse(hovered);
                    return;

                case GameState.ResponseMode.OPTION:
                    break;

                default:
                    return;
            }

            if (gs.GetResponseMode() != GameState.ResponseMode.OPTION) return;

            if (Input.GetKeyDown(KeyCode.R)) PressButton(gs, im, "Reroll", "Refresh");
            if (Input.GetKeyDown(KeyCode.F)) PressButton(gs, im, "Lock", "Freeze");
            if (Input.GetKeyDown(KeyCode.Q)) PressButton(gs, im, "TechUp", "Upgrade");
            if (hovered == null || sellQueue.ContainsKey(hovered.GetEntityId())) return;

            if (space && shift) Quick(gs, im, hovered, magnetize: true);   // Shift+Space also fires Space
            else if (space) Quick(gs, im, hovered, magnetize: false);
            if (Input.GetKeyDown(KeyCode.S)) QuickSell(gs, im, hovered);
            if (e && IsMyBoard(hovered)) im.DoNetworkResponse(hovered);   // activate; the game shows why not
        }

        // ---------- Space / S ----------

        void Quick(GameState gs, InputManager im, Entity v, bool magnetize)
        {
            if (IsShop(v)) Buy(gs, v);
            else if (IsMyBoard(v)) Sell(gs, v);
            else if (IsMyHand(v))
            {
                if (!v.IsMinion()) Cast(gs, im, v);
                else if (magnetize && v.HasTag(GAME_TAG.MAGNETIC) && Board(Player.Side.FRIENDLY).Any(m => m.HasRace(TAG_RACE.MECHANICAL)))
                {
                    magnetId = v.GetEntityId();
                    Hint("Magnetic: 1-8 or E picks a Mech, Esc cancels", "Магнит: 1-8 или E выбирает меха, Esc отменяет");
                }
                else PlayMinion(gs, im, v, 0);
            }
        }

        void QuickSell(GameState gs, InputManager im, Entity v)
        {
            if (IsMyBoard(v)) Sell(gs, v);
            else if (IsMyHand(v) && !v.IsMinion()) Fail("Spells can't be sold", "Заклинания нельзя продать");
            else if (IsMyHand(v))
            {
                sellAfterId = v.GetEntityId();
                if (!PlayMinion(gs, im, v, 0)) sellAfterId = 0;
            }
        }

        void MagnetSelect(GameState gs, InputManager im, Entity hovered, int digit, bool e)
        {
            var m = gs.GetEntity(magnetId);
            if (m == null || !IsMyHand(m) || gs.GetResponseMode() != GameState.ResponseMode.OPTION || Input.GetKeyDown(KeyCode.Escape))
            {
                magnetId = 0;
                return;
            }
            var board = Board(Player.Side.FRIENDLY);
            Entity mech = null;
            if (digit > 0) mech = digit <= board.Count ? board[digit - 1] : null;
            else if (e && hovered != null && board.Contains(hovered)) mech = hovered;
            else return;
            if (mech == null || !mech.HasRace(TAG_RACE.MECHANICAL) || sellQueue.ContainsKey(mech.GetEntityId()))
            {
                Fail("Not a valid target", "Неподходящая цель");
                return;
            }
            magnetId = 0;
            PlayMinion(gs, im, m, board.IndexOf(mech) + 1);   // dropped left of the Mech = magnetized
        }

        // ---------- the game's own flows, without the mouse drag ----------

        // InputManager.DropHeldMinionLikeCard, with the slot picked by us instead of the mouse. slot: 1-based, 0 = right end.
        bool PlayMinion(GameState gs, InputManager im, Entity v, int slot)
        {
            var card = v.GetCard();
            var zone = ZoneMgr.Get().FindZoneOfType<ZonePlay>(Player.Side.FRIENDLY);
            int used = Board(Player.Side.FRIENDLY).Count;
            if (used >= gs.GetMaxFriendlySlotsPerPlayer(v))
            {
                PlayErrors.DisplayPlayError(PlayErrors.ErrorType.REQ_MINION_CAP, null, v);
                return false;
            }
            if (slot <= 0) slot = used + 1;
            int pos = ZoneMgr.Get().PredictZonePosition(v, zone, slot);
            gs.SetSelectedOptionPosition(pos);
            if (!im.DoNetworkResponse(v))
            {
                gs.SetSelectedOptionPosition(0);
                return false;
            }
            if (v.GetZone() == TAG_ZONE.HAND)
            {
                var t = Traverse.Create(im);
                t.Field("m_lastZoneChangeList").SetValue(ZoneMgr.Get().AddPredictedLocalZoneChange(card, zone, slot, pos));
                t.Method("PredictSpentMana", new[] { typeof(Entity) }).GetValue(v);
                zone.OnMagneticPlay(card, pos);
                if (gs.EntityHasTargets(v))
                {
                    t.Field("m_targetReticleManager").GetValue<TargetReticleManager>()?.CreateFriendlyTargetArrow(v, true, true);
                    t.Field("m_battlecrySourceCard").SetValue(card);
                }
            }
            return true;
        }

        // InputManager.DropHeldSpellLikeCard; a targeted spell aims from the hand (1-8 / E / click, Esc cancels).
        void Cast(GameState gs, InputManager im, Entity v)
        {
            if (!gs.HasResponse(v, false))
            {
                PlayErrors.DisplayPlayError(gs.GetErrorType(v), gs.GetErrorParam(v), v);
                return;
            }
            if (!im.DoNetworkResponse(v)) return;
            var t = Traverse.Create(im);
            if (gs.IsInTargetMode())
            {
                t.Field("m_targetReticleManager").GetValue<TargetReticleManager>()?.CreateFriendlyTargetArrow(v, true, true);
                return;
            }
            if (gs.IsInSubOptionMode()) return;   // Choose One options are on screen
            var card = v.GetCard();
            t.Field("m_lastZoneChangeList").SetValue(ZoneMgr.Get().AddLocalZoneChange(card, TAG_ZONE.PLAY));
            t.Method("PredictSpentMana", new[] { typeof(Entity) }).GetValue(v);
            if (v.IsSpell())
            {
                t.Method("ActivatePowerUpSpell", new[] { typeof(Card) }).GetValue(card);
                t.Method("ActivatePlaySpell", new[] { typeof(Card) }).GetValue(card);
            }
        }

        void Buy(GameState gs, Entity v)
        {
            if (v.HasTag(GAME_TAG.IS_A_SHOP_CHOICE_CARD)) InputManager.Get().DoNetworkResponse(v);
            else SendHoverTarget(gs, v, "DragBuy", showError: true);   // TB_BaconShop_DragBuy, _DragBuy_Spell
        }

        void Sell(GameState gs, Entity v) => SendHoverTarget(gs, v, "DragSell", showError: true);   // TB_BaconShop_DragSell

        // MoveMinionHoverTarget.DropCardOnHoverTarget: buying (drop on the hand) and selling (drop on Bob) are both
        // a POWER option of a hover-target entity with the dragged minion as its target.
        bool SendHoverTarget(GameState gs, Entity held, string idPart, bool showError)
        {
            var list = gs.GetOptionsPacket()?.List;
            if (list == null) return false;
            int id = held.GetEntityId();
            var mainErr = PlayErrors.ErrorType.INVALID;
            var targetErr = PlayErrors.ErrorType.INVALID;
            int? mainParam = null, targetParam = null;
            Entity errSource = null;
            for (int i = 0; i < list.Count; i++)
            {
                var o = list[i];
                if (o.Type != Network.Options.Option.OptionType.POWER) continue;
                var target = gs.GetEntity(o.Main.ID);
                if (target == null || !target.IsMoveMinionHoverTarget() || target.GetCardId().IndexOf(idPart, StringComparison.OrdinalIgnoreCase) < 0) continue;
                errSource = target;
                if (!o.Main.IsValidTarget(id))
                {
                    targetErr = o.Main.GetErrorForTarget(id);
                    targetParam = o.Main.GetErrorParamForTarget(id);
                    continue;
                }
                if (!o.Main.PlayErrorInfo.IsValid())
                {
                    mainErr = o.Main.PlayErrorInfo.PlayError;
                    mainParam = o.Main.PlayErrorInfo.PlayErrorParam;
                    continue;
                }
                gs.SetSelectedOption(i);
                gs.SetSelectedOptionTarget(id);
                gs.SendOption();
                return true;
            }
            if (showError && errSource != null)
            {
                if (mainErr != PlayErrors.ErrorType.INVALID && mainErr != PlayErrors.ErrorType.REQ_TARGET_TO_PLAY) PlayErrors.DisplayPlayError(mainErr, mainParam, errSource);
                else if (targetErr != PlayErrors.ErrorType.INVALID && targetErr != PlayErrors.ErrorType.REQ_TARGET_TO_PLAY) PlayErrors.DisplayPlayError(targetErr, targetParam, errSource);
            }
            return false;
        }

        // Refresh / Freeze / Upgrade are GAME_MODE_BUTTON entities; clicking one is DoNetworkResponse on it.
        void PressButton(GameState gs, InputManager im, string idPart, string name)
        {
            var b = Buttons(gs).FirstOrDefault(x => x.GetCardId().IndexOf(idPart, StringComparison.OrdinalIgnoreCase) >= 0);
            if (b == null)
            {
                Log.LogWarning($"{name}: no button with '{idPart}' in its card id (see the button list above)");
                return;
            }
            im.DoNetworkResponse(b);
        }

        // ---------- S: sell once it has landed ----------

        void TrackSells(GameState gs)
        {
            if (sellAfterId != 0)
            {
                var m = gs.GetEntity(sellAfterId);
                var mode = gs.GetResponseMode();
                bool choosing = mode == GameState.ResponseMode.SUB_OPTION || mode == GameState.ResponseMode.OPTION_TARGET;
                if (m == null) sellAfterId = 0;                                   // gone: part of a triple
                else if (IsMyBoard(m))
                {
                    sellQueue[sellAfterId] = Time.time + QuickSellDelay;
                    sellGiveUp[sellAfterId] = Time.time + QuickSellDelay + SellTimeout;
                    sellAfterId = 0;
                }
                else if (IsMyHand(m) && !choosing && InputManager.Get().GetBattlecrySourceCard() == null && !PlayPending(gs, m))
                    sellAfterId = 0;                                              // Esc: back in the hand, not sold
            }
            if (sellQueue.Count == 0) return;
            foreach (var id in sellQueue.Keys.ToList())
            {
                var m = gs.GetEntity(id);
                if (m == null || !IsMyBoard(m) || Time.time > sellGiveUp[id]) { sellQueue.Remove(id); sellGiveUp.Remove(id); continue; }
                if (Time.time < sellQueue[id] || gs.GetResponseMode() != GameState.ResponseMode.OPTION) continue;
                if (SendHoverTarget(gs, m, "DragSell", showError: false)) { sellQueue.Remove(id); sellGiveUp.Remove(id); }
            }
        }

        // the play was sent and the server has not moved the card yet
        static bool PlayPending(GameState gs, Entity m) => m.GetCard() != null && m.GetCard().GetZone() is ZonePlay;

        // ---------- hero pick ----------

        void HeroPick(GameState gs, InputManager im)
        {
            var mm = MulliganManager.Get();
            if (mm == null) return;
            var t = Traverse.Create(mm);
            if (heroConfirmId != 0)
            {
                var selected = t.Method("GetCurrentSelectedChooseOneEntity").GetValue<Entity>();
                if (selected != null && selected.GetEntityId() == heroConfirmId)
                {
                    heroConfirmId = 0;
                    t.Method("OnMulliganButtonReleased", new[] { typeof(UIEvent) }).GetValue(new object[] { null });
                }
                else if (Time.time > heroConfirmUntil) heroConfirmId = 0;
                return;
            }
            var heroes = t.Field("m_startingCards").GetValue<List<Card>>();
            if (heroes == null) return;
            int digit = Digit();
            Card pick = null;
            if (digit > 0 && digit <= heroes.Count) pick = heroes[digit - 1];
            else if (Input.GetKeyDown(KeyCode.Space) || Input.GetKeyDown(KeyCode.E))
            {
                var over = im.GetMousedOverCard();
                if (over != null && heroes.Contains(over)) pick = over;
            }
            if (pick == null || pick.GetEntity() == null) return;
            mm.ToggleHoldState(pick);
            heroConfirmId = pick.GetEntity().GetEntityId();
            heroConfirmUntil = Time.time + 2f;
        }

        // ---------- helpers ----------

        static int Digit()
        {
            for (int i = 1; i <= 8; i++)
                if (Input.GetKeyDown(KeyCode.Alpha0 + i) || Input.GetKeyDown(KeyCode.Keypad0 + i)) return i;
            return 0;
        }

        static List<Entity> Board(Player.Side side)
        {
            var zone = ZoneMgr.Get()?.FindZoneOfType<ZonePlay>(side);
            if (zone == null) return new List<Entity>();
            return zone.GetCards().Select(c => c.GetEntity()).Where(x => x != null && x.IsMinion()).ToList();
        }

        static bool IsMyBoard(Entity v) => v.GetZone() == TAG_ZONE.PLAY && v.IsMinion() && v.IsControlledByFriendlySidePlayer();
        static bool IsMyHand(Entity v) => v.GetZone() == TAG_ZONE.HAND && v.IsControlledByFriendlySidePlayer();
        static bool IsShop(Entity v) => v.HasTag(GAME_TAG.IS_A_SHOP_CHOICE_CARD) || (v.GetZone() == TAG_ZONE.PLAY && !v.IsControlledByFriendlySidePlayer() && (v.IsMinion() || v.IsBaconSpell()));

        static IEnumerable<Entity> Buttons(GameState gs) =>
            gs.GetEntityMap().Values.Where(x => x.IsGameModeButton() && x.IsControlledByFriendlySidePlayer());

        static void LogButtons(GameState gs)
        {
            foreach (var b in Buttons(gs)) Log.LogInfo($"button {b.GetCardId()} slot {b.GetTag(GAME_TAG.GAME_MODE_BUTTON_SLOT)}");
            foreach (var h in gs.GetEntityMap().Values.Where(x => x.IsMoveMinionHoverTarget())) Log.LogInfo($"hover target {h.GetCardId()} slot {h.GetTag(GAME_TAG.MOVE_MINION_HOVER_TARGET_SLOT)}");
        }

        static bool Russian() => Localization.GetLocale().ToString() == "ruRU";
        static void Hint(string en, string ru) => GameplayErrorManager.Get()?.DisplayMessage(Russian() ? ru : en);
        static void Fail(string en, string ru) => Hint(en, ru);
    }
}
