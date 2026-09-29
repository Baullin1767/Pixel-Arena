using System;
using System.Collections;
using System.Collections.Generic;
using Mirror;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace PixelArena
{
    /// <summary>Runtime Canvas UI for the LAN MVP.</summary>
    [DefaultExecutionOrder(500)]
    [RequireComponent(typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster))]
    public sealed class PixelArenaUI : MonoBehaviour
    {
        public enum CanvasRole : byte { Menu, Arena }

        [SerializeField] CanvasRole canvasRole;
        public CanvasRole Role { get => canvasRole; set => canvasRole = value; }

        enum StartMode : byte { None, Host, Server, Client }
        sealed class FeedEntry { public string Text; public float ExpiresAt; }

        const float FeedLifetime = 6f;
        const int MaxFeedEntries = 6;
        const float HitMarkerDuration = .16f;
        const float DamageFlashDuration = .42f;
        static readonly Color Background = new(.018f, .027f, .045f, .96f);
        static readonly Color Panel = new(.035f, .052f, .078f, .97f);
        static readonly Color Accent = new(.18f, .82f, .96f, 1f);
        static readonly Color AccentDark = new(.075f, .32f, .42f, 1f);
        static readonly Color TextPrimary = new(.92f, .96f, 1f, 1f);
        static readonly Color TextMuted = new(.58f, .68f, .76f, 1f);
        static readonly Color Danger = new(.95f, .16f, .11f, 1f);

        NetManager manager;
        NetworkIdentity localIdentity;
        PlayerMotor localMotor;
        PlayerCombat localCombat;
        BunkerController localBunker;
        readonly List<FeedEntry> feed = new();
        readonly List<Image> crosshair = new();
        readonly List<Image> damageEdges = new();

        string address = "localhost";
        string localStatus = string.Empty;
        string errorStatus = string.Empty;
        string interactionPrompt = string.Empty;
        StartMode lastMode;
        float nextPromptRefresh;
        float hitMarkerUntil;
        float damageFlashStarted;
        float damageFlashIntensity;
        bool retrying;

        Font font;
        GameObject canvasObject, connectionRoot, pauseRoot, hudRoot, addressGroup, reloadRoot;
        InputField addressInput;
        Text connectionHeading, connectionStatus, primaryButtonText, disconnectButtonText, pauseDisconnectText;
        Text healthText, weaponText, ammoText, killFeedText, bunkerText, promptText, respawnText;
        Button hostButton, connectButton, serverButton, primaryButton, leaveButton, disconnectButton, retryButton, resumeButton;
        Image healthFill, reloadFill;

        void Awake()
        {
            BuildCanvas();
        }

        void OnDestroy()
        {
            UnbindManager();
        }

        void Update()
        {
            BindManager();
            RefreshLocalPlayer();
            TrimFeed();
            bool playing = manager != null && manager.ClientPhase == MatchPhase.Playing && localMotor != null;
            if (!playing || !localMotor.LocalInputEnabled)
            {
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
            }
            if (playing && localMotor.LocalInputEnabled && Time.unscaledTime >= nextPromptRefresh)
            {
                nextPromptRefresh = Time.unscaledTime + .1f;
                interactionPrompt = localMotor.GetInteractionPrompt();
            }
            else if (!playing || !localMotor.LocalInputEnabled) interactionPrompt = string.Empty;
            localBunker = playing ? BunkerController.Local : null;
            RefreshCanvas(playing);
        }

        void BuildCanvas()
        {
            font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            canvasObject = gameObject;
            var canvas = canvasObject.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 100;
            canvas.pixelPerfect = true;
            var scaler = canvasObject.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = .5f;
            EnsureEventSystem();
            BuildConnectionMenu();
            BuildPauseMenu();
            BuildHud();
        }

        void EnsureEventSystem()
        {
            if (FindAnyObjectByType<EventSystem>() != null) return;
            new GameObject("Pixel Arena Event System", typeof(EventSystem), typeof(InputSystemUIInputModule));
        }

        void BuildConnectionMenu()
        {
            connectionRoot = CreateRect("Connection Menu", canvasObject.transform, Vector2.zero, Vector2.one,
                Vector2.zero, Vector2.zero).gameObject;
            AddImage(connectionRoot, Background).raycastTarget = true;
            RectTransform panel = CreateRect("Panel", connectionRoot.transform, Vector2.one * .5f, Vector2.one * .5f,
                new Vector2(620, 660), Vector2.zero);
            AddImage(panel.gameObject, Panel);
            AddSideAccent(panel);
            CreateText("Title", panel, "PIXEL ARENA", 46, FontStyle.Bold, TextAnchor.MiddleCenter, Accent,
                new Vector2(36, -26), new Vector2(548, 62), new Vector2(0, 1));
            CreateText("Subtitle", panel, "LAN MULTIPLAYER PROTOTYPE", 16, FontStyle.Bold, TextAnchor.MiddleCenter,
                TextMuted, new Vector2(36, -86), new Vector2(548, 28), new Vector2(0, 1));
            connectionHeading = CreateText("Heading", panel, string.Empty, 24, FontStyle.Bold, TextAnchor.MiddleLeft,
                TextPrimary, new Vector2(52, -142), new Vector2(516, 36), new Vector2(0, 1));
            connectionStatus = CreateText("Status", panel, string.Empty, 18, FontStyle.Normal, TextAnchor.UpperLeft,
                TextMuted, new Vector2(52, -184), new Vector2(516, 74), new Vector2(0, 1));

            RectTransform addressRect = CreateRect("Address Group", panel, new Vector2(0, 1), new Vector2(0, 1),
                new Vector2(516, 84), new Vector2(52, -274));
            addressGroup = addressRect.gameObject;
            CreateText("Label", addressRect, "SERVER ADDRESS", 14, FontStyle.Bold, TextAnchor.MiddleLeft, TextMuted,
                Vector2.zero, new Vector2(516, 24), new Vector2(0, 1));
            addressInput = CreateInput(addressRect, new Vector2(0, -32), new Vector2(516, 46));
            addressInput.text = address;
            addressInput.onValueChanged.AddListener(value => address = value);

            hostButton = CreateButton("Host", panel, new Vector2(52, -388), new Vector2(252, 48), () => StartNetwork(StartMode.Host));
            connectButton = CreateButton("Connect", panel, new Vector2(316, -388), new Vector2(252, 48), () => StartNetwork(StartMode.Client));
            serverButton = CreateButton("Dedicated Server", panel, new Vector2(52, -448), new Vector2(516, 48), () => StartNetwork(StartMode.Server));
            primaryButton = CreateButton("Play / Find Match", panel, new Vector2(52, -328), new Vector2(516, 48), PrimaryAction, out primaryButtonText);
            leaveButton = CreateButton("Leave Match", panel, new Vector2(52, -388), new Vector2(516, 48), () => manager?.ClickLeaveRoom());
            disconnectButton = CreateButton("Disconnect", panel, new Vector2(52, -448), new Vector2(516, 48), StopNetwork, out disconnectButtonText);
            retryButton = CreateButton("Retry Last Connection", panel, new Vector2(52, -532), new Vector2(516, 48), () => StartCoroutine(RetryLast()));
        }

        void BuildPauseMenu()
        {
            pauseRoot = CreateRect("Pause Menu", canvasObject.transform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero).gameObject;
            AddImage(pauseRoot, new Color(0, 0, 0, .48f)).raycastTarget = true;
            RectTransform panel = CreateRect("Panel", pauseRoot.transform, Vector2.one * .5f, Vector2.one * .5f,
                new Vector2(460, 380), Vector2.zero);
            AddImage(panel.gameObject, Panel);
            AddSideAccent(panel);
            CreateText("Title", panel, "PAUSED", 42, FontStyle.Bold, TextAnchor.MiddleCenter, Accent,
                new Vector2(32, -28), new Vector2(396, 58), new Vector2(0, 1));
            CreateText("Hint", panel, "Escape releases the cursor", 16, FontStyle.Normal, TextAnchor.MiddleCenter,
                TextMuted, new Vector2(32, -88), new Vector2(396, 28), new Vector2(0, 1));
            resumeButton = CreateButton("Resume", panel, new Vector2(48, -146), new Vector2(364, 48), () => localMotor?.SetLocalInputEnabled(true));
            CreateButton("Leave Match", panel, new Vector2(48, -206), new Vector2(364, 48), () => manager?.ClickLeaveRoom());
            CreateButton("Disconnect", panel, new Vector2(48, -266), new Vector2(364, 48), StopNetwork, out pauseDisconnectText);
        }

        void BuildHud()
        {
            hudRoot = CreateRect("HUD", canvasObject.transform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero).gameObject;
            CreateDamageEdges();
            CreateCrosshair();
            RectTransform health = CreateRect("Health", hudRoot.transform, Vector2.zero, Vector2.zero,
                new Vector2(340, 44), new Vector2(42, 50));
            AddImage(health.gameObject, new Color(0, 0, 0, .75f));
            RectTransform healthFillRect = CreateRect("Fill", health, Vector2.zero, Vector2.one,
                new Vector2(-6, -6), new Vector2(3, 3));
            healthFill = AddImage(healthFillRect.gameObject, new Color(.08f, .82f, .38f, .95f));
            healthFill.type = Image.Type.Filled;
            healthFill.fillMethod = Image.FillMethod.Horizontal;
            healthText = CreateText("Value", health, string.Empty, 20, FontStyle.Bold, TextAnchor.MiddleLeft,
                TextPrimary, new Vector2(14, 0), new Vector2(312, 44), Vector2.zero);
            weaponText = CreateText("Weapon", hudRoot.transform, string.Empty, 28, FontStyle.Bold, TextAnchor.MiddleRight,
                TextPrimary, new Vector2(-500, 112), new Vector2(450, 42), new Vector2(1, 0));
            ammoText = CreateText("Ammo", hudRoot.transform, string.Empty, 32, FontStyle.Bold, TextAnchor.MiddleRight,
                Accent, new Vector2(-500, 66), new Vector2(450, 44), new Vector2(1, 0));
            RectTransform reload = CreateRect("Reload", hudRoot.transform, new Vector2(1, 0), new Vector2(1, 0),
                new Vector2(370, 38), new Vector2(-80, 18));
            reloadRoot = reload.gameObject;
            CreateText("Label", reload, "RELOADING", 14, FontStyle.Bold, TextAnchor.MiddleCenter, TextPrimary,
                new Vector2(0, 14), new Vector2(370, 22), Vector2.zero);
            RectTransform reloadBack = CreateRect("Bar", reload, Vector2.zero, Vector2.zero, new Vector2(370, 12), Vector2.zero);
            AddImage(reloadBack.gameObject, new Color(0, 0, 0, .75f));
            RectTransform reloadFillRect = CreateRect("Fill", reloadBack, Vector2.zero, Vector2.one, new Vector2(-4, -4), new Vector2(2, 2));
            reloadFill = AddImage(reloadFillRect.gameObject, Accent);
            reloadFill.type = Image.Type.Filled;
            reloadFill.fillMethod = Image.FillMethod.Horizontal;
            killFeedText = CreateText("Kill Feed", hudRoot.transform, string.Empty, 19, FontStyle.Bold, TextAnchor.UpperRight,
                TextPrimary, new Vector2(-610, -40), new Vector2(560, 210), Vector2.one);
            bunkerText = CreateText("Bunker", hudRoot.transform, string.Empty, 25, FontStyle.Bold, TextAnchor.MiddleCenter,
                Accent, new Vector2(-350, -32), new Vector2(700, 48), new Vector2(.5f, 1));
            promptText = CreateText("Interaction Prompt", hudRoot.transform, string.Empty, 28, FontStyle.Bold,
                TextAnchor.MiddleCenter, TextPrimary, new Vector2(-400, -430), new Vector2(800, 50), new Vector2(.5f, 1));
            respawnText = CreateText("Respawn", hudRoot.transform, "RESPAWNING…", 42, FontStyle.Bold,
                TextAnchor.MiddleCenter, Danger, new Vector2(-400, -505), new Vector2(800, 70), new Vector2(.5f, 1));
        }

        void CreateCrosshair()
        {
            CreateCrosshairPart(new Vector2(-12, -1), new Vector2(9, 2));
            CreateCrosshairPart(new Vector2(3, -1), new Vector2(9, 2));
            CreateCrosshairPart(new Vector2(-1, 3), new Vector2(2, 9));
            CreateCrosshairPart(new Vector2(-1, -12), new Vector2(2, 9));
        }

        void CreateCrosshairPart(Vector2 position, Vector2 size)
        {
            RectTransform rect = CreateRect("Crosshair", hudRoot.transform, Vector2.one * .5f, Vector2.one * .5f, size, position);
            crosshair.Add(AddImage(rect.gameObject, Color.white));
        }

        void CreateDamageEdges()
        {
            damageEdges.Add(CreateEdge("Damage Top", new Vector2(0, 1), Vector2.one, new Vector2(0, 34)));
            damageEdges.Add(CreateEdge("Damage Bottom", Vector2.zero, new Vector2(1, 0), new Vector2(0, 34)));
            damageEdges.Add(CreateEdge("Damage Left", Vector2.zero, new Vector2(0, 1), new Vector2(34, 0)));
            damageEdges.Add(CreateEdge("Damage Right", new Vector2(1, 0), Vector2.one, new Vector2(34, 0)));
        }

        Image CreateEdge(string name, Vector2 anchorMin, Vector2 anchorMax, Vector2 sizeDelta)
        {
            RectTransform rect = CreateRect(name, hudRoot.transform, anchorMin, anchorMax, sizeDelta, Vector2.zero);
            Image image = AddImage(rect.gameObject, new Color(.9f, .02f, .01f, 0));
            image.raycastTarget = false;
            return image;
        }

        void RefreshCanvas(bool playing)
        {
            bool paused = playing && (localMotor == null || !localMotor.LocalInputEnabled);
            bool showMenu = canvasRole == CanvasRole.Menu && !playing;
            bool showArena = canvasRole == CanvasRole.Arena && playing;
            connectionRoot.SetActive(showMenu);
            pauseRoot.SetActive(showArena && paused);
            hudRoot.SetActive(showArena);
            if (showArena)
            {
                RefreshHud();
                if (paused)
                {
                    resumeButton.interactable = localMotor != null && localMotor.IsAlive && localMotor.MovementEnabled;
                    pauseDisconnectText.text = NetworkServer.active ? "STOP HOST" : "DISCONNECT";
                }
            }
            else if (showMenu) RefreshConnectionMenu();
        }

        void RefreshConnectionMenu()
        {
            bool clientActive = NetworkClient.active;
            bool connected = NetworkClient.isConnected;
            bool serverActive = NetworkServer.active;
            string status = !string.IsNullOrWhiteSpace(errorStatus) ? errorStatus
                : manager != null && !string.IsNullOrWhiteSpace(manager.StatusText) ? manager.StatusText : localStatus;
            SetActive(hostButton, false); SetActive(connectButton, false); SetActive(serverButton, false);
            SetActive(primaryButton, false); SetActive(leaveButton, false); SetActive(disconnectButton, false);
            SetActive(retryButton, false); addressGroup.SetActive(false);
            if (manager == null)
            {
                connectionHeading.text = "NETWORK UNAVAILABLE";
                connectionStatus.text = "NetManager is not present in the loaded menu scene.";
                return;
            }
            if (serverActive && !clientActive)
            {
                connectionHeading.text = "DEDICATED SERVER RUNNING";
                connectionStatus.text = "Rooms are created when clients press Play.";
                SetActive(primaryButton, true); primaryButtonText.text = "STOP SERVER"; primaryButton.interactable = true;
                return;
            }
            if (clientActive && !connected)
            {
                connectionHeading.text = "CONNECTING";
                connectionStatus.text = string.IsNullOrWhiteSpace(status) ? "Connecting to " + address + "…" : status;
                SetActive(primaryButton, true); primaryButtonText.text = "CANCEL"; primaryButton.interactable = true;
                return;
            }
            if (connected)
            {
                connectionHeading.text = NetworkServer.active ? "HOST CONNECTED" : "CLIENT CONNECTED";
                connectionStatus.text = status;
                SetActive(primaryButton, true);
                primaryButtonText.text = manager.ClientPhase == MatchPhase.Error ? "RETRY MATCH" : "PLAY / FIND MATCH";
                primaryButton.interactable = manager.ClientPhase != MatchPhase.Loading
                    && manager.ClientPhase != MatchPhase.Leaving && manager.ClientPhase != MatchPhase.Playing;
                SetActive(leaveButton, manager.ClientMatchId != Guid.Empty);
                SetActive(disconnectButton, true);
                disconnectButtonText.text = NetworkServer.active ? "STOP HOST" : "DISCONNECT";
                return;
            }
            connectionHeading.text = "CONNECT TO ARENA";
            connectionStatus.text = string.IsNullOrWhiteSpace(status) ? "Host a local match or connect to a LAN server." : status;
            addressGroup.SetActive(true);
            if (!addressInput.isFocused && addressInput.text != address) addressInput.text = address;
            SetActive(hostButton, true); SetActive(connectButton, true); SetActive(serverButton, true);
            SetActive(retryButton, lastMode != StartMode.None && !retrying);
        }

        void PrimaryAction()
        {
            if (manager == null) return;
            if (NetworkServer.active && !NetworkClient.active) manager.StopServer();
            else if (NetworkClient.active && !NetworkClient.isConnected) manager.StopClient();
            else if (NetworkClient.isConnected) manager.ClickJoinRoom();
        }

        void RefreshHud()
        {
            if (localCombat != null)
            {
                float ratio = localCombat.MaxHealth > 0 ? Mathf.Clamp01(localCombat.Health / localCombat.MaxHealth) : 0;
                healthFill.fillAmount = ratio;
                healthText.text = "HP   " + Mathf.CeilToInt(localCombat.Health) + " / " + Mathf.CeilToInt(localCombat.MaxHealth);
                WeaponSettings weapon = localCombat.SelectedWeapon;
                weaponText.text = weapon != null ? weapon.displayName.ToUpperInvariant() : "WEAPON";
                ammoText.text = localCombat.MagazineAmmo + "  /  " + localCombat.ReserveAmmo;
                reloadRoot.SetActive(localCombat.IsReloading);
                reloadFill.fillAmount = localCombat.ReloadProgress;
                respawnText.gameObject.SetActive(localCombat.IsDead);
            }
            else
            {
                healthFill.fillAmount = 0; healthText.text = weaponText.text = ammoText.text = string.Empty;
                reloadRoot.SetActive(false); respawnText.gameObject.SetActive(false);
            }
            promptText.text = interactionPrompt;
            RefreshKillFeed(); RefreshBunker(); RefreshEffects();
        }

        void RefreshKillFeed()
        {
            if (feed.Count == 0) { killFeedText.text = string.Empty; return; }
            var lines = new string[feed.Count];
            for (int i = 0; i < feed.Count; i++) lines[i] = feed[feed.Count - 1 - i].Text;
            killFeedText.text = string.Join("\n", lines);
        }

        void RefreshBunker()
        {
            if (localBunker == null) { bunkerText.text = string.Empty; return; }
            switch (localBunker.Phase)
            {
                case BunkerPhase.Countdown: bunkerText.text = "BUNKER DETONATION   " + FormatTime(localBunker.RemainingSeconds); break;
                case BunkerPhase.Cooldown:
                    bunkerText.text = (localBunker.DoorsClosed ? "BUNKER SEALED   " : "BUNKER COOLDOWN   ")
                        + FormatTime(localBunker.RemainingSeconds); break;
                default: bunkerText.text = "BUNKER READY"; break;
            }
        }

        void RefreshEffects()
        {
            Color crosshairColor = Time.unscaledTime < hitMarkerUntil ? Danger : new Color(1, 1, 1, .9f);
            foreach (Image image in crosshair) image.color = crosshairColor;
            float elapsed = Time.unscaledTime - damageFlashStarted;
            float alpha = damageFlashIntensity > 0 && elapsed < DamageFlashDuration
                ? damageFlashIntensity * (1 - Mathf.Clamp01(elapsed / DamageFlashDuration)) : 0;
            if (alpha == 0) damageFlashIntensity = 0;
            foreach (Image image in damageEdges) image.color = new Color(.9f, .02f, .01f, alpha);
        }

        void BindManager()
        {
            var current = NetworkManager.singleton as NetManager;
            if (current == manager) return;
            UnbindManager(); manager = current;
            if (manager == null) return;
            address = string.IsNullOrWhiteSpace(manager.networkAddress) ? "localhost" : manager.networkAddress;
            if (addressInput != null) addressInput.text = address;
            manager.ClientStatusChanged += OnClientStatusChanged;
            manager.KillFeedReceived += OnKillFeedReceived;
        }

        void UnbindManager()
        {
            if (manager != null)
            {
                manager.ClientStatusChanged -= OnClientStatusChanged;
                manager.KillFeedReceived -= OnKillFeedReceived;
            }
            manager = null; localIdentity = null; localMotor = null; SetLocalCombat(null); localBunker = null;
        }

        void RefreshLocalPlayer()
        {
            var identity = NetworkClient.localPlayer;
            if (identity == localIdentity) return;
            localIdentity = identity;
            localMotor = identity != null ? identity.GetComponent<PlayerMotor>() : null;
            SetLocalCombat(identity != null ? identity.GetComponent<PlayerCombat>() : null);
            interactionPrompt = string.Empty;
        }

        void SetLocalCombat(PlayerCombat value)
        {
            if (localCombat == value) return;
            if (localCombat != null)
            {
                localCombat.LocalDamageTaken -= OnLocalDamageTaken;
                localCombat.LocalHitConfirmed -= OnLocalHitConfirmed;
            }
            localCombat = value;
            if (localCombat != null)
            {
                localCombat.LocalDamageTaken += OnLocalDamageTaken;
                localCombat.LocalHitConfirmed += OnLocalHitConfirmed;
            }
            hitMarkerUntil = 0; damageFlashIntensity = 0;
        }

        void OnLocalDamageTaken(float normalizedDamage)
        {
            damageFlashStarted = Time.unscaledTime;
            damageFlashIntensity = Mathf.Clamp(.28f + normalizedDamage * 1.6f, .3f, .72f);
        }
        void OnLocalHitConfirmed() => hitMarkerUntil = Time.unscaledTime + HitMarkerDuration;
        void OnClientStatusChanged(MatchPhase phase, string detail)
        {
            localStatus = detail ?? string.Empty;
            if (phase == MatchPhase.Error) errorStatus = localStatus;
            else if (phase == MatchPhase.Loading || phase == MatchPhase.Playing) errorStatus = string.Empty;
            if (phase == MatchPhase.Loading) feed.Clear();
        }

        void OnKillFeedReceived(KillFeedMessage message)
        {
            uint localNetId = NetworkClient.localPlayer != null ? NetworkClient.localPlayer.netId : 0;
            string victim = message.victimNetId == localNetId ? "You" : "Player " + message.victimNetId;
            string cause = string.IsNullOrWhiteSpace(message.cause) ? "defeated" : message.cause;
            string text;
            if (message.killerNetId == 0) text = victim + " — " + cause;
            else
            {
                string killer = message.killerNetId == localNetId ? "You" : "Player " + message.killerNetId;
                text = killer + " → " + victim + "  [" + cause + "]";
            }
            feed.Add(new FeedEntry { Text = text, ExpiresAt = Time.unscaledTime + FeedLifetime });
            TrimFeed();
        }

        void TrimFeed()
        {
            float now = Time.unscaledTime;
            for (int i = feed.Count - 1; i >= 0; i--) if (feed[i].ExpiresAt <= now) feed.RemoveAt(i);
            while (feed.Count > MaxFeedEntries) feed.RemoveAt(0);
        }

        static string FormatTime(double seconds)
        {
            int total = Mathf.Max(0, Mathf.CeilToInt((float)seconds));
            return (total / 60).ToString("00") + ":" + (total % 60).ToString("00");
        }

        void StartNetwork(StartMode mode)
        {
            if (manager == null) return;
            localStatus = errorStatus = string.Empty; lastMode = mode;
            try
            {
                switch (mode)
                {
                    case StartMode.Host: manager.StartHost(); break;
                    case StartMode.Server: manager.StartServer(); break;
                    case StartMode.Client:
                        string target = string.IsNullOrWhiteSpace(address) ? "localhost" : address.Trim();
                        address = target; manager.networkAddress = target; manager.StartClient(); break;
                }
            }
            catch (Exception exception) { localStatus = exception.Message; Debug.LogException(exception); }
        }

        IEnumerator RetryLast()
        {
            if (retrying || lastMode == StartMode.None) yield break;
            retrying = true; StopNetwork(); yield return null; BindManager(); StartNetwork(lastMode); retrying = false;
        }

        void StopNetwork()
        {
            if (manager == null) return;
            if (NetworkServer.active && NetworkClient.active) manager.StopHost();
            else if (NetworkClient.active) manager.StopClient();
            else if (NetworkServer.active) manager.StopServer();
            localIdentity = null; localMotor = null; SetLocalCombat(null); localBunker = null;
            interactionPrompt = string.Empty; feed.Clear();
        }

        static void SetActive(Component component, bool active) => component.gameObject.SetActive(active);

        RectTransform CreateRect(string name, Transform parent, Vector2 anchorMin, Vector2 anchorMax,
            Vector2 sizeDelta, Vector2 anchoredPosition)
        {
            var gameObject = new GameObject(name, typeof(RectTransform));
            var rect = gameObject.GetComponent<RectTransform>();
            rect.SetParent(parent, false); rect.anchorMin = anchorMin; rect.anchorMax = anchorMax;
            rect.pivot = anchorMin == anchorMax ? anchorMin : Vector2.one * .5f;
            rect.sizeDelta = sizeDelta; rect.anchoredPosition = anchoredPosition;
            return rect;
        }

        static Image AddImage(GameObject target, Color color)
        {
            var image = target.AddComponent<Image>(); image.color = color; return image;
        }

        void AddSideAccent(RectTransform panel)
        {
            RectTransform accent = CreateRect("Accent", panel, Vector2.zero, new Vector2(0, 1), new Vector2(5, 0), Vector2.zero);
            AddImage(accent.gameObject, Accent).raycastTarget = false;
        }

        Text CreateText(string name, Transform parent, string value, int size, FontStyle style,
            TextAnchor alignment, Color color, Vector2 position, Vector2 dimensions, Vector2 anchor)
        {
            RectTransform rect = CreateRect(name, parent, anchor, anchor, dimensions, position);
            var text = rect.gameObject.AddComponent<Text>();
            text.font = font; text.text = value; text.fontSize = size; text.fontStyle = style;
            text.alignment = alignment; text.color = color; text.raycastTarget = false;
            text.horizontalOverflow = HorizontalWrapMode.Wrap; text.verticalOverflow = VerticalWrapMode.Truncate;
            return text;
        }

        Button CreateButton(string label, Transform parent, Vector2 position, Vector2 dimensions,
            UnityEngine.Events.UnityAction action) => CreateButton(label, parent, position, dimensions, action, out _);

        Button CreateButton(string label, Transform parent, Vector2 position, Vector2 dimensions,
            UnityEngine.Events.UnityAction action, out Text labelText)
        {
            RectTransform rect = CreateRect(label + " Button", parent, new Vector2(0, 1), new Vector2(0, 1), dimensions, position);
            Image image = AddImage(rect.gameObject, AccentDark);
            var button = rect.gameObject.AddComponent<Button>(); button.targetGraphic = image;
            var colors = button.colors;
            colors.normalColor = AccentDark; colors.highlightedColor = new Color(.1f, .48f, .62f, 1);
            colors.pressedColor = Accent; colors.selectedColor = colors.highlightedColor;
            colors.disabledColor = new Color(.12f, .16f, .19f, .75f); colors.colorMultiplier = 1; button.colors = colors;
            button.onClick.AddListener(action);
            labelText = CreateText("Label", rect, label.ToUpperInvariant(), 18, FontStyle.Bold,
                TextAnchor.MiddleCenter, TextPrimary, Vector2.zero, Vector2.zero, Vector2.one * .5f);
            RectTransform labelRect = labelText.rectTransform;
            labelRect.anchorMin = Vector2.zero; labelRect.anchorMax = Vector2.one; labelRect.pivot = Vector2.one * .5f;
            labelRect.sizeDelta = Vector2.zero; labelRect.anchoredPosition = Vector2.zero;
            return button;
        }

        InputField CreateInput(Transform parent, Vector2 position, Vector2 dimensions)
        {
            RectTransform rect = CreateRect("Address Input", parent, new Vector2(0, 1), new Vector2(0, 1), dimensions, position);
            Image image = AddImage(rect.gameObject, new Color(.015f, .025f, .04f, 1));
            RectTransform textRect = CreateRect("Text", rect, Vector2.zero, Vector2.one, new Vector2(-24, -10), Vector2.zero);
            var text = textRect.gameObject.AddComponent<Text>();
            text.font = font; text.fontSize = 18; text.color = TextPrimary; text.alignment = TextAnchor.MiddleLeft;
            text.supportRichText = false;
            var input = rect.gameObject.AddComponent<InputField>();
            input.targetGraphic = image; input.textComponent = text; input.lineType = InputField.LineType.SingleLine;
            input.characterLimit = 128; input.caretColor = Accent; input.selectionColor = new Color(Accent.r, Accent.g, Accent.b, .35f);
            return input;
        }
    }
}
