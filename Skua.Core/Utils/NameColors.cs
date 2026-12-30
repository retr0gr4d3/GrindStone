using Skua.Core.Interfaces;

namespace Skua.Core.Utils;

/// <summary>The colours of the name above a character.</summary>
public static class NameColors
{
    public const int Upgraded = 0x8CD5FF;
    public const int Staff = 0xFECB38;
    private const int Default = 0xFFFFFF;

    /// <summary>
    /// The colour the game itself gives this character's name, by the rules of its Avatar.initAvatar: the server's
    /// intColorName, else one for the access level. Below -1 intColorName is an animation, which the game draws anew
    /// every frame, so what is returned then only shows for a moment.
    /// </summary>
    public static int FromServer(IFlashUtil flash)
    {
        int fromServer = flash.GetGameObject<int>("world.myAvatar.objData.intColorName", -1);
        if (fromServer >= 0)
            return fromServer;

        return flash.GetGameObject<int>("world.myAvatar.objData.intAccessLevel", 0) switch
        {
            100 or 50 => 0xBB6DFF,
            60 or 61 or 62 => Staff,
            40 => 0x50FF28,
            30 => 0x00CE91,
            _ => flash.GetGameObject<int>("world.myAvatar.objData.iUpgDays", -1) >= 0 ? Upgraded : Default
        };
    }
}
