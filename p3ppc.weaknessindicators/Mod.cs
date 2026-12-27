using p3ppc.weaknessindicators.Configuration;
using p3ppc.weaknessindicators.Template;
using Reloaded.Hooks.Definitions;
using Reloaded.Hooks.Definitions.X64;
using IReloadedHooks = Reloaded.Hooks.ReloadedII.Interfaces.IReloadedHooks;

namespace p3ppc.weaknessindicators;

public unsafe class Mod : ModBase
{
    private const int TaskArgs = 0x48;
    private const int PanelTask = 0xFF8;
    private const int PanelAction = 0xB60;
    private const int PanelSkills = 0xBCA;
    private const int PanelSkillCount = 0xBDA;
    private const int TargetSkill = 0x1290;

    private const int ManagerAction = 0x1A8;
    private const int ManagerFirstUnit = 0x1B0;
    private const int ActionUnit = 0x38;
    private const int UnitFlags = 0x1E;
    private const int UnitLive = 0x38;
    private const int UnitNext = 0x570;
    private const int LiveIsEnemy = 0xA2;
    private const int LiveEnemyId = 0xA4;
    private const int LiveData = 0xCE0;

    private const int TargetFlags = 0x1270;
    private const int LiveHpFade = 0xCB0;

    private const int CursorPhase = 0x2;
    private const int CursorTime = 0x4;
    private const int CursorIntro = 0x8;
    private const int CursorSpin = 0xC;
    private const int CursorLast = 0x10;
    private const int CursorFlags = 0x18;
    private const ushort DrawBase = 1, DrawHp = 2, DrawFrame = 4, Intro = 0x10;

    private const uint Weak = 0x08000000;
    private const int Almighty = 7;
    private const int Elements = 10;
    private const int AnalyzedBits = 0x2C * 8;
    private const int KnownBits = 0x1A8 * 8;

    private const int BattlePanel = 0xB;
    private const int WeakText = 0x4A;
    private const int WeakStar = 0x4B;
    private const int CursorBase = 0x45;

    private Config _config;

    private IHook<SkillRowDelegate>? _skillRowHook;
    private IHook<CursorDelegate>? _cursorHook;
    private AffinityDelegate? _affinity;
    private DamageTypeDelegate? _damageType;
    private SpriteDelegate? _sprite;
    private BlendDelegate? _blend;
    private FrameTimeDelegate? _frameTime;

    private nint _manager;
    private uint* _analyzed;
    private uint* _known;

    public Mod(ModContext context)
    {
        _config = context.Configuration;
        if (!Utils.Initialise(context.Logger, context.ModLoader) || context.Hooks == null)
        {
            return;
        }
        IReloadedHooks hooks = context.Hooks;

        Utils.SigScan("48 8B C4 53 56 57 41 56 48 81 EC C8 00 00 00 44 0F 29 40 ?? 48 8B F9", "BtlRenderSkillInfo", address =>
        {
            _skillRowHook = hooks.CreateHook<SkillRowDelegate>(SkillRow, address).Activate();
        });

        Utils.SigScan("48 8B C4 48 89 58 ?? 48 89 68 ?? 48 89 70 ?? 48 89 78 ?? 41 54 41 56 41 57 48 81 EC 90 00 00 00 0F 29 70 ?? 4C 8B F9", "target cursor", address =>
        {
            _frameTime = hooks.CreateWrapper<FrameTimeDelegate>(Utils.GetCallTarget(address + 0xA8), out _);
            _cursorHook = hooks.CreateHook<CursorDelegate>(Cursor, address).Activate();
        });

        Utils.SigScan("40 53 57 41 54 41 55 41 56 48 83 EC 20 48 8B F9 4C 0F BF E2", "ApplyPassiveAffinityModifier", address =>
        {
            _affinity = hooks.CreateWrapper<AffinityDelegate>(address, out _);
        });

        Utils.SigScan("48 89 5C 24 08 57 48 83 EC 20 48 89 CF 0F B7 DA 48 8D 0D ?? ?? ?? ?? E8 ?? ?? ?? ?? 48 85 FF 74 ?? 8B 05 ?? ?? ?? ?? 35", "skill damage type", address =>
        {
            _damageType = hooks.CreateWrapper<DamageTypeDelegate>(address, out _);
        });

        Utils.SigScan("48 8D 0D ?? ?? ?? ?? 48 63 DA 0F 28 F3 41 8B F8 E8 ?? ?? ?? ?? 0F B6 44 24 68 F3 0F 10 66 14", "RenderUISprite", address =>
        {
            _sprite = hooks.CreateWrapper<SpriteDelegate>(address - 0x17, out _);
        });

        Utils.SigScan("40 53 48 83 EC 20 0F B7 D9 48 8D 0D ?? ?? ?? ?? E8 ?? ?? ?? ?? 8B CB 85 DB 74 40 83 E9 01 74 3B", "sprite blend", address =>
        {
            _blend = hooks.CreateWrapper<BlendDelegate>(address, out _);
        });

        Utils.SigScan("48 8D 0D ?? ?? ?? ?? E8 ?? ?? ?? ?? 48 8B 1D ?? ?? ?? ?? 48 8B 9B B0 01 00 00 48 85 DB 74 ?? 48 89 7C 24 30 BF 01 02 00 00", "battle manager", address =>
        {
            _manager = Utils.GetGlobalAddress(address + 15);
        });

        Utils.SigScan("48 8D 0D ?? ?? ?? ?? 8B C3 48 C1 E8 05 BA 01 00 00 00 4C 8D 04 81", "analyzed enemies", address =>
        {
            _analyzed = (uint*)Utils.GetGlobalAddress(address + 3);
        });

        Utils.SigScan("33 D2 48 8D 05 ?? ?? ?? ?? 8D 4A 06 0F 1F 40 00 48 89 10", "known affinities", address =>
        {
            _known = (uint*)Utils.GetGlobalAddress(address + 5);
        });
    }

    public override void ConfigurationUpdated(Config configuration) => _config = configuration;

    private void SkillRow(nint panel, int row, float x, float y, byte alpha, int selected, int description)
    {
        _skillRowHook!.OriginalFunction(panel, row, x, y, alpha, selected, description);

        if (!_config.SkillMenu || _sprite == null || (uint)row >= *(ushort*)(panel + PanelSkillCount))
        {
            return;
        }

        short skill = *(short*)(panel + PanelSkills + row * 2);
        int type = DamageType(*(nint*)(panel + PanelAction), skill);
        if (type < 0 || !AnyEnemyWeak(type))
        {
            return;
        }

        nint args = *(nint*)(*(nint*)(panel + PanelTask) + TaskArgs);
        _sprite(args, BattlePanel, WeakText, x + 141, y + 1, 0xFF, 0xFF, 0xFF, alpha);
    }

    // Swaps in the WEAK cursor the same way P3P swaps in its shield cursor for Null, Repel and Drain
    private void Cursor(nint task, nint state, nint live, float* position)
    {
        if (!IsWeakTarget(task, live))
        {
            _cursorHook!.OriginalFunction(task, state, live, position);
            return;
        }

        nint args = *(nint*)(task + TaskArgs);
        short* phase = (short*)(state + CursorPhase);
        float* time = (float*)(state + CursorTime);
        ushort* flags = (ushort*)(state + CursorFlags);
        float step = _frameTime!() * 0.5f;
        float x = position[0], y = position[1];
        float alpha = 1;

        if (*phase == 1)
        {
            StartCursor(state, live);
            alpha = 0;
        }
        else if (*phase == 2)
        {
            if ((*(ushort*)(args + TargetFlags) & 2) != 0)
            {
                StartCursor(state, live);
            }
            else
            {
                float k = *time * 0.25f;
                float ease = 2 * k - k * k;
                x = *(float*)(state + CursorLast) + (x - *(float*)(state + CursorLast)) * ease;
                y = *(float*)(state + CursorLast + 4) + (y - *(float*)(state + CursorLast + 4)) * ease;
                *time += step;
                if (*time >= 4)
                {
                    StartCursor(state, live);
                }
            }
        }
        else if (*phase == 3)
        {
            alpha = Math.Max(0, 1 - *time * 0.125f);
            *time += step;
            if (*time >= 8)
            {
                *phase = 0;
                *flags = 0;
            }
        }
        else if (*phase == 4)
        {
            if ((*flags & Intro) != 0)
            {
                *time += step;
                if (*(short*)(state + CursorIntro) == 0 && *time >= 2)
                {
                    *(short*)(state + CursorIntro) = 1;
                    *flags |= DrawHp | DrawFrame;
                }
                else if (*time >= 11)
                {
                    *flags &= unchecked((ushort)~Intro);
                }
            }
            *(float*)(state + CursorLast) = position[0];
            *(float*)(state + CursorLast + 4) = position[1];
        }

        float pulse = 0.8f + 0.2f * MathF.Sin(*time * MathF.PI / 5);

        // Same additive orange as the game's reflect/shield target cursor
        if ((*flags & DrawFrame) != 0)
        {
            _blend!(2);
            _sprite!(args, BattlePanel, WeakStar, x - 28, y - 23, 0xFF, 0x66, 0x00, (byte)(alpha * pulse * 255));
            _blend(0);
        }
        if ((*flags & DrawBase) != 0)
        {
            _sprite!(args, BattlePanel, CursorBase, x - 12, y - 11, 0x15, 0x15, 0x15, 0xFF);
        }

        // The game's own renderer draws the HP bar when it's the only flag left and the cursor is idle
        short savedPhase = *phase;
        ushort savedFlags = *flags;
        *phase = 0;
        *flags = (ushort)(savedFlags & DrawHp);
        float* drawn = stackalloc float[2] { x, y };
        _cursorHook!.OriginalFunction(task, state, live, drawn);
        *phase = savedPhase;
        *flags = savedFlags;
    }

    private static void StartCursor(nint state, nint live)
    {
        *(int*)(live + LiveHpFade) = 0;
        *(ushort*)(state + CursorFlags) |= DrawBase | Intro;
        *(long*)(state + CursorTime) = 0;
        *(long*)(state + 0x1C) = 0;
        *(int*)(state + 0x24) = 0;
        *(short*)(state + CursorPhase) = 4;
    }

    private bool IsWeakTarget(nint task, nint live)
    {
        if (!_config.TargetHover || _sprite == null || _blend == null || _frameTime == null || _manager == 0 || *(nint*)_manager == 0)
        {
            return false;
        }
        if (*(byte*)(live + LiveIsEnemy) == 0)
        {
            return false;
        }

        nint args = *(nint*)(task + TaskArgs);
        int type = DamageType(*(nint*)(*(nint*)_manager + ManagerAction), *(short*)(args + TargetSkill));
        return type >= 0 && IsWeak(live, type);
    }

    private int DamageType(nint action, short skill)
    {
        if (_damageType == null || skill < 0 || action == 0)
        {
            return -1;
        }

        nint actor = *(nint*)(action + ActionUnit);
        nint data = actor != 0 ? *(nint*)(actor + LiveData) : 0;
        int type = (sbyte)(byte)_damageType(data, (ushort)skill);
        return type >= 0 && type < Elements && type != Almighty ? type : -1;
    }

    private bool AnyEnemyWeak(int type)
    {
        if (_manager == 0 || *(nint*)_manager == 0)
        {
            return false;
        }

        nint unit = *(nint*)(*(nint*)_manager + ManagerFirstUnit);
        for (int i = 0; unit != 0 && i < 64; i++)
        {
            nint live = *(nint*)(unit + UnitLive);
            if ((*(byte*)(unit + UnitFlags) & 9) == 9 && live != 0 && *(byte*)(live + LiveIsEnemy) != 0 && IsWeak(live, type))
            {
                return true;
            }
            unit = *(nint*)(unit + UnitNext);
        }
        return false;
    }

    private bool IsWeak(nint live, int type)
    {
        nint data = *(nint*)(live + LiveData);
        if (_affinity == null || data == 0 || (_affinity(data, (short)type) & Weak) == 0)
        {
            return false;
        }
        return !_config.OnlyKnown || IsKnown(*(ushort*)(live + LiveEnemyId), type);
    }

    private bool IsKnown(ushort enemy, int type)
    {
        if (_analyzed != null && enemy < AnalyzedBits && (_analyzed[enemy >> 5] & (1u << (enemy & 31))) != 0)
        {
            return true;
        }
        int bit = enemy * Elements + type;
        return _known != null && bit < KnownBits && (_known[bit >> 5] & (1u << (bit & 31))) != 0;
    }

    [Function(CallingConventions.Microsoft)]
    private delegate void SkillRowDelegate(nint panel, int row, float x, float y, byte alpha, int selected, int description);

    [Function(CallingConventions.Microsoft)]
    private delegate void CursorDelegate(nint task, nint state, nint live, float* position);

    [Function(CallingConventions.Microsoft)]
    private delegate uint AffinityDelegate(nint data, short type);

    [Function(CallingConventions.Microsoft)]
    private delegate ulong DamageTypeDelegate(nint data, ushort skill);

    [Function(CallingConventions.Microsoft)]
    private delegate void SpriteDelegate(nint args, int resource, int sprite, float x, float y, byte r, byte g, byte b, byte a);

    [Function(CallingConventions.Microsoft)]
    private delegate void BlendDelegate(short mode);

    [Function(CallingConventions.Microsoft)]
    private delegate float FrameTimeDelegate();

#pragma warning disable CS8618
    public Mod() { }
#pragma warning restore CS8618
}
