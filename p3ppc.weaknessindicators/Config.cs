using p3ppc.weaknessindicators.Template.Configuration;
using System.ComponentModel;
using System.ComponentModel.DataAnnotations;

namespace p3ppc.weaknessindicators.Configuration;

public class Config : Configurable<Config>
{
    [Display(Order = 0)]
    [DisplayName("Skill Menu")]
    [Description("Shows the WEAK sprite next to skills that hit an enemy's weakness.")]
    [DefaultValue(true)]
    public bool SkillMenu { get; set; } = true;

    [Display(Order = 1)]
    [DisplayName("Target Hover")]
    [Description("Shows the WEAK burst on an enemy when you hover it with an attack it's weak to.")]
    [DefaultValue(true)]
    public bool TargetHover { get; set; } = true;

    [Display(Order = 2)]
    [DisplayName("Only Known Weaknesses")]
    [Description("Like P4G, only shows weaknesses you've found. An enemy counts once it's analyzed, or once that element is known (Progressive Analyze records these when you hit).")]
    [DefaultValue(true)]
    public bool OnlyKnown { get; set; } = true;
}

public class ConfiguratorMixin : ConfiguratorMixinBase
{
}
