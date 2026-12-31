# Sashimono: Banners of the Wasteland

Source code of the Kenshi mod for the [Meitou Client](https://github.com/VlcekM/MeitouClient). It adds banners worn on the back, in the style of the Japanese sashimono: 48 faction banners and 12 for your own faction, each in six qualities, with an inventory slot of their own.

This is the source of **version 1.7.2**. To play, download the mod instead:

- [Steam Workshop](https://steamcommunity.com/sharedfiles/filedetails/?id=3863974625)
- [Nexus Mods](https://www.nexusmods.com/kenshi/mods/2373)

It needs Meitou Client 0.49 or newer and does not work in the original Kenshi or with RE_Kenshi. [LEAF](https://steamcommunity.com/sharedfiles/filedetails/?id=3846717847) is optional and makes the cloth move.

## Report a bug

Use the [bug report form](https://github.com/DzikiRumcajs/sashimono-banners/issues/new?template=bug_report.yml). You need a free GitHub account.

## What is here

| Path | What it is |
| --- | --- |
| `BannerMod.cs` | The plugin: slot, quality looks, squads that carry banners, cloth, storms, rain, settings |
| `BannerHeading.cs` | The "Banners" heading in the crafting list |
| `BannerBlood.cs` | Blood on the banners |
| `BannerShops.cs` | Which faction's banners a shop sells, by who owns its town |
| `BannerSlot.csproj` | Project file that builds `BannerSlot.dll` |
| `wet.glsl` | Shader for rain and blood |
| `Banner.mod` | Items, blueprints and shops. Open it with Kenshi's Forgotten Construction Set |
| `leaf.json` | How LEAF moves each banner |
| `meitou.json` | Tells Meitou how to load the plugin |

The models, textures and icons are not in this repository because of their size (about 770 MB). They are in the Steam and Nexus downloads.

## Build

You need the [.NET SDK](https://dotnet.microsoft.com/download) 10 and an unpacked Meitou Client.

```
dotnet build -c Release -p:MeitouDir="C:\path\to\Meitou"
```

`MeitouDir` is the folder that holds `MeitouClient.dll`. The result is `bin/Release/net10.0/BannerSlot.dll`.

Built with .NET SDK 10.0.116 against the Linux release of Meitou 0.49.1, it is byte for byte the DLL in the released mod.

## Try your build

1. Install the mod from Steam or Nexus.
2. Replace `BannerSlot.dll` in the mod's `Banner` folder with yours. If you changed `Banner.mod`, `leaf.json`, `meitou.json` or `wet.glsl`, copy those too.
3. Start the game through the Meitou Launcher with Banner enabled.

In multiplayer the server and every player need exactly the same files.

## Licence

The code (the `.cs` and `.csproj` files and `wet.glsl`) is free software under the GNU General Public License, version 3 or later. See [LICENSE](LICENSE).

The permissions for the rest of the mod are on its [Nexus page](https://www.nexusmods.com/kenshi/mods/2373).

## Credits

By DzikiRumcajs. Made with generative AI (Claude by Anthropic) under the author's direction; the author chose the designs and tested the mod in the game.

Kenshi is by Lo-Fi Games. This is an unofficial fan mod. The emblems of the game's own factions are redrawn after the game, and the arms, skulls and bones of the Fogmen banner and the fish and skull of the Fishmen banner are Kenshi's own models. Thanks to the makers of Meitou and to PZA for LEAF.
