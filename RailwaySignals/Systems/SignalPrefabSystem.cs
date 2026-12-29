using System;
using System.Collections.Generic;
using Game;
using Game.Common;
using Game.Prefabs;
using RailwaySignals.Signalling;
using Unity.Collections;
using Unity.Entities;

namespace RailwaySignals.Systems
{
    /// <summary>
    /// Finds the object prefabs the mod's own signal assets are built from, by the names their
    /// .Prefab files give them. The files hold no component type from the mod's DLL: the game can
    /// read a Paradox mod's prefabs before it loads the DLL, and drops any type it cannot resolve.
    /// </summary>
    public partial class SignalPrefabSystem : GameSystemBase
    {
        public static readonly int kAssetCount = Enum.GetValues(typeof(SignalAsset)).Length;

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

        private void Resolve()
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

            foreach (KeyValuePair<string, SignalAsset> pair in kAssetsByName)
            {
                if (m_Prefabs[(int)pair.Value] == Entity.Null)
                {
                    Mod.log.Warn($"No prefab named {pair.Key} is loaded, so no {pair.Value} will be placed.");
                }
            }
            m_Resolved = true;
        }
    }
}
