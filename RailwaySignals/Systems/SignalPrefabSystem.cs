using System;
using System.Collections.Generic;
using Colossal.IO.AssetDatabase;
using Colossal.PSI.Common;
using Game;
using Game.Common;
using Game.Prefabs;
using Game.PSI;
using Game.SceneFlow;
using Game.UI.Localization;
using RailwaySignals.Signalling;
using Unity.Collections;
using Unity.Entities;

namespace RailwaySignals.Systems
{
    /// <summary>
    /// Finds the object prefabs the mod's own signal assets are built from, by the names their
    /// .Prefab files give them. The files hold no component type from the mod's DLL: the game can
    /// read a Paradox mod's prefabs before it loads the DLL, and drops any type it cannot resolve.
    /// The game can also register a Paradox mod's files and never add its prefabs, when the mod
    /// updates as the game starts, so the system adds any it skipped itself: once in the main menu,
    /// and again before a city or the editor opens.
    /// </summary>
    public partial class SignalPrefabSystem : GameSystemBase
    {
        public static readonly int kAssetCount = Enum.GetValues(typeof(SignalAsset)).Length;

        private const string kNotification = "RailwaySignals.Assets";

        private static readonly LocalizedString kNotificationTitle = LocalizedString.Value("Railway Signals");

        private static readonly Dictionary<string, SignalAsset> kAssetsByName = new Dictionary<string, SignalAsset>
        {
            { "Railway Signal Line Side", SignalAsset.Mast },
            { "Railway Signal Home Lamp", SignalAsset.HomeHead },
            { "Railway Signal Automatic Lamp", SignalAsset.AutomaticHead },
            { "Railway Signal Gantry", SignalAsset.Gantry },
            { "Railway Signal Gantry Cage", SignalAsset.GantryCage }
        };

        private PrefabSystem m_PrefabSystem;

        private EntityQuery m_Query;

        private readonly Entity[] m_Prefabs = new Entity[kAssetCount];

        private bool m_Resolved;

        private bool m_MenuChecked;

        protected override void OnCreate()
        {
            base.OnCreate();
            m_PrefabSystem = World.GetOrCreateSystemManaged<PrefabSystem>();
            m_Query = GetEntityQuery(new EntityQueryDesc
            {
                All = new[] { ComponentType.ReadOnly<PrefabData>(), ComponentType.ReadOnly<ObjectData>() },
                None = new[] { ComponentType.ReadOnly<Deleted>() }
            });
        }

        protected override void OnUpdate()
        {
            // A Paradox mod's DLL can load after the main menu has finished loading, so the menu's
            // OnGameLoadingComplete may never reach this system
            if (m_MenuChecked || GameManager.instance.gameMode != GameMode.MainMenu)
            {
                return;
            }
            m_MenuChecked = true;
            if (!Resolve() && AddSkippedPrefabs())
            {
                NotificationSystem.Pop(kNotification, 3f, kNotificationTitle,
                    LocalizedString.Value("Signal assets loaded. Ready to open a city."),
                    progressState: ProgressState.Complete);
            }
        }

        protected override void OnGamePreload(Colossal.Serialization.Entities.Purpose purpose, GameMode mode)
        {
            base.OnGamePreload(purpose, mode);
            if (mode.IsGameOrEditor() && !Resolve())
            {
                AddSkippedPrefabs();
            }
        }

        /// <summary>The prefab to instantiate for this part of a signal, or Entity.Null if the asset is missing.</summary>
        public Entity GetSignalPrefab(SignalAsset asset)
        {
            // Re-importing an asset destroys its prefab entity and registers a new one, which
            // leaves the cache pointing at an entity that no longer exists. A missing asset is
            // held as Null and stays that way until something calls Invalidate.
            for (int i = 0; m_Resolved && i < m_Prefabs.Length; i++)
            {
                if (m_Prefabs[i] != Entity.Null && !EntityManager.Exists(m_Prefabs[i]))
                {
                    m_Resolved = false;
                }
            }
            if (!m_Resolved)
            {
                Resolve();
            }
            return m_Prefabs[(int)asset];
        }

        /// <summary>Drops the cache so the next lookup goes back to the prefab entities.</summary>
        public void Invalidate()
        {
            m_Resolved = false;
        }

        // Returns whether every signal asset was found
        private bool Resolve()
        {
            Array.Clear(m_Prefabs, 0, m_Prefabs.Length);
            NativeArray<Entity> entities = m_Query.ToEntityArray(Allocator.Temp);
            for (int i = 0; i < entities.Length; i++)
            {
                if (!m_PrefabSystem.TryGetPrefab(entities[i], out PrefabBase prefab)
                    || !kAssetsByName.TryGetValue(prefab.name, out SignalAsset asset))
                {
                    continue;
                }
                if (m_Prefabs[(int)asset] != Entity.Null)
                {
                    Mod.log.Warn($"More than one prefab is named {prefab.name}; using the first found.");
                    continue;
                }
                m_Prefabs[(int)asset] = entities[i];
            }
            entities.Dispose();
            m_Resolved = true;
            return Array.IndexOf(m_Prefabs, Entity.Null) < 0;
        }

        // Adds every prefab in the mod's folder, as the game does for a mod. Returns whether that
        // leaves every signal asset loaded, and warns the player if it does not
        private bool AddSkippedPrefabs()
        {
            if (!GameManager.instance.modManager.TryGetExecutableAsset(typeof(Mod).Assembly, out ExecutableAsset dll))
            {
                throw new InvalidOperationException("The mod manager has no record of the Railway Signals assembly.");
            }
            // The asset database stores every path with forward slashes
            string folder = dll.path.Substring(0, dll.path.LastIndexOf('/') + 1);
            int added = 0;
            // AddPrefab turns down a prefab it already has, so this is safe while the game is still adding them
            foreach (PrefabAsset asset in dll.database.GetAssets(default(SearchFilter<PrefabAsset>)))
            {
                if (asset.path.StartsWith(folder, StringComparison.Ordinal)
                    && asset.Load() is PrefabBase prefab
                    && m_PrefabSystem.AddPrefab(prefab))
                {
                    added++;
                }
            }
            Mod.log.Info($"Some signal assets were missing, so added {added} prefabs from {folder}");
            if (Resolve())
            {
                return true;
            }

            foreach (KeyValuePair<string, SignalAsset> pair in kAssetsByName)
            {
                if (m_Prefabs[(int)pair.Value] == Entity.Null)
                {
                    Mod.log.Warn($"No prefab named {pair.Key} is loaded, so no {pair.Value} will be placed.");
                }
            }
            NotificationSystem.Push(kNotification, kNotificationTitle,
                LocalizedString.Value("Could not load the signal assets, so no signals will be placed. Restart the game to try again."),
                progressState: ProgressState.Warning,
                onClicked: () => NotificationSystem.Pop(kNotification));
            return false;
        }
    }
}
