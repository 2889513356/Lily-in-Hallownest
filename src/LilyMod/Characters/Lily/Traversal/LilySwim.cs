// 莉莉水面游泳动画的时序接线：把 HK 的 swimming / move_input / vertical_input
// 交给 LilySwimSelector 选出 EL 原版动作。动画本身来自运行时骨骼，不新增贴图。
using System;
using UnityEngine;

namespace LilyMod
{
    public partial class LilyActor
    {
        // 转身是一次性动画，用一个时间窗口让状态机播完再回到游动/待机。
        // EL swim/swim_forward_turn = 0.433s、swim/swim_idle_turn = 0.267s（spine/anims.txt）。
        float _swimTurnUntil;
        int _swimLastDir;
        bool _swimWasActive;

        /// <summary>HK 的 vertical_input（上游为正）。字段早已缓存，此前未参与动画选择。</summary>
        float VertInput()
        {
            if (_fiVertInput == null) return 0f;
            try { return Convert.ToSingle(_fiVertInput.GetValue(Obj())); }
            catch { return 0f; }
        }

        /// <summary>
        /// 每帧更新游泳方向记忆，返回当前是否处于一次性转身窗口。
        /// 非游泳时重置，避免离水后残留方向导致下次入水立刻播转身。
        /// </summary>
        bool UpdateSwimTurn(bool swimming, float mv)
        {
            if (!swimming)
            {
                _swimWasActive = false;
                _swimTurnUntil = 0f;
                _swimLastDir = 0;
                return false;
            }
            if (!_swimWasActive)
            {
                _swimWasActive = true;
                _swimLastDir = 0;
                _swimTurnUntil = 0f;
            }
            int dir = mv > LilySwimSelector.Deadzone ? 1
                    : mv < -LilySwimSelector.Deadzone ? -1 : 0;
            if (dir != 0)
            {
                if (_swimLastDir != 0 && dir != _swimLastDir && Time.time >= _swimTurnUntil)
                    _swimTurnUntil = Time.time + 0.433f;
                _swimLastDir = dir;
            }
            return Time.time < _swimTurnUntil;
        }
    }
}
