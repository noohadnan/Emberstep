using System;
using System.Collections.Generic;
using UnityEngine;

namespace Emberstep
{
    /// <summary>
    /// Three gifts left out in the town on the last day, each under a column of gold light. They help against the dragon that night, and
    /// walking to them shows the hero the open places where she will fight.
    /// </summary>
    public class Offerings : MonoBehaviour
    {
        const float Near = 1.7f;
        static readonly (string id, string words, Vector3 at)[] Gifts =
        {
            ("sake", "SACRED SAKE  ·  ONE MORE FLASK TONIGHT", new Vector3(36f, 0.05f, 2f)),
            ("coal", "SHRINE EMBER  ·  YOUR EMBER IS FULL", new Vector3(0f, 0.05f, 56f)),
            ("ward", "FOX WARD  ·  HER FIRE BURNS A THIRD LESS", new Vector3(-44f, 0.05f, 0f)),
        };

        readonly List<int> _left = new List<int>();
        public int Found => Gifts.Length - _left.Count;
        public int Count => Gifts.Length;
        public event Action<string> Taken;

        public void SetOut()
        {
            _left.Clear();
            for (int i = 0; i < Gifts.Length; i++) _left.Add(i);
        }

        /// <summary>At dusk whatever was not fetched is gone.</summary>
        public void Clear() => _left.Clear();

        void Update()
        {
            var siege = SiegeDirector.Instance;
            if (_left.Count == 0 || siege == null || siege.Phase != SiegePhase.Day) return;
            var hero = PlayerController3D.Hero;
            for (int i = _left.Count - 1; i >= 0; i--)
            {
                var gift = Gifts[_left[i]];
                FoxFire.DrawColumn(gift.at, true);
                if (GameLoop.Instance.State != RunState.Running || (hero.transform.position - gift.at).sqrMagnitude > Near * Near) continue;
                _left.RemoveAt(i);
                switch (gift.id)
                {
                    case "sake": hero.TakeFlask(); break;
                    case "coal": hero.FillEmber(); break;
                    case "ward": FoxFire.Bite = 0.67f; break;
                }
                GameLoop.Instance.Notify(CombatMoment.PerfectDodge, hero.Chest);
                siege.Say(gift.words, 3.5f);
                Taken?.Invoke("offering_" + gift.id);
            }
        }
    }
}
