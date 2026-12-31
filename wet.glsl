// Rain and blood on the banners.
// Rain: the game wets every worn item itself, but it takes a whole banner for cloth, which soaks the water up and holds few drops. Here the pole, the
// metal, the bone and the leather get the smooth face that wet wood and metal have, so that the game's drops stand on them, and the wet cloth goes a
// little darker.
// Blood: the game lays a wearer's blood round the body by the way a surface faces, which on a flat cloth gives upright stripes. Banners are taken out of
// that (BannerSlot.dll, BannerBlood); here their blood lies in uneven patches and spatters fixed to the place on the banner, so it moves with the cloth.
// meitouCharacterValue (BannerSlot.dll, RainLook): x which picture layout the banner has (1 to 127) plus 128 times the pattern of its stains (0 to 31),
// y how wet it is (0 to 1), z how much blood is on it (0 to 1), w the blood's colour (0xRRGGBB as a number). Dry and clean, nothing changes.
// This file only uses what the game promises to mods, nothing of the game's own shader.

float holds(vec2 p, int layout_)
{
    // p: the place in the banner's picture, 0 to 2048. How well its material holds water on top: metal 1, wood 0.85, leather 0.5, cloth and rope 0.
    const float metal = 1.0, wood = 0.85, bone = 0.85, leather = 0.5;
    if (layout_ == 1)   // most banners
    {
        if (p.x > 1384.0) return p.y < 648.0 ? wood : p.y < 1176.0 ? leather : p.y < 1584.0 ? metal : 0.0;
        return p.y > 1584.0 && (p.x < 430.0 || p.x > 720.0) ? metal : 0.0;
    }
    if (layout_ == 2)   // Holy Nation
    {
        if (p.x > 1672.0)
        {
            if (p.y < 1210.0) return p.y < 440.0 ? wood : p.y < 690.0 ? leather : p.y < 880.0 ? metal : p.y < 1030.0 ? 0.0 : metal;
            if (p.y < 1660.0) return p.y < 1390.0 ? 0.0 : leather;                                          // tassel and cord; the book's cover
            if (p.y < 1890.0) return p.x < 1897.0 ? 0.0 : metal;                                            // prayer strips; the lantern's panes
            return p.x < 1766.0 ? 0.0 : p.x < 1860.0 ? leather : metal;                                     // pages; wax; the lantern's and the book's metal
        }
        return p.y > 1880.0 ? metal : 0.0;
    }
    if (layout_ == 3)   // United Cities
    {
        if (p.x > 1500.0)
        {
            if (p.y < 1610.0) return p.y < 420.0 ? 0.0 : p.y < 1020.0 || p.y > 1390.0 || p.x > 1774.0 ? metal : 0.0;
            return p.x < 1853.0 ? metal : p.x < 1941.0 ? wood : 0.0;                                        // the dove's wings; the edict's rollers; cords
        }
        if (p.x > 956.0) return p.y < 600.0 ? wood : p.y < 900.0 ? leather : p.y < 1140.0 || p.y > 1820.0 ? metal : 0.0;   // the last are the cats
        return 0.0;
    }
    if (layout_ == 4)   // Shek Kingdom
    {
        if (p.y < 1134.0) return 0.0;
        if (p.y < 1434.0) return p.x < 585.0 ? wood : p.x < 1170.0 ? bone : p.x < 1755.0 ? leather : bone;
        if (p.y < 1674.0) return p.x < 409.0 ? metal : p.x < 819.0 ? 0.0 : p.x < 1433.0 ? metal : bone;
        return p.x < 1280.0 ? metal : p.x < 1440.0 ? wood : p.x < 1600.0 ? metal : 0.0;                    // helmet and blade; cuts in the pole; brass; lashings
    }
    if (layout_ == 5)   // Fogmen
    {
        if (p.y < 560.0) return p.x < 640.0 ? wood : p.x < 1152.0 ? leather : p.x < 1536.0 ? metal : 0.0;
        return p.y < 1640.0 ? bone : leather;
    }
    if (layout_ >= 43 && layout_ <= 48)   // Black Dog, Skeleton Bandits, Cannibal Hunters, Kral's Chosen, Grayflayers, Thrall Masters
    {
        int n = layout_ - 43;
        if (p.x > 1712.0)   // what hangs from the bar and the pole
        {
            if (p.y < 648.0)    // tally sticks; cogs; name tags; beads; hooks; chain. Below them the cord
                return p.y > 500.0 ? 0.0 : n == 0 || n == 2 ? wood : n == 3 ? bone : metal;
            if (p.y < 1176.0)   // sabre; dial; jug; bowl; knife; control box
                return n == 2 ? wood : metal;
            if (p.y < 1584.0)   // straw hat; oil can; crossbow; horn; sandals; cage
                return n == 0 ? 0.0 : n == 2 || n == 4 ? wood : n == 3 ? bone : metal;
            return 0.0;
        }
        if (p.x > 1384.0) return p.y < 648.0 ? wood : p.y < 1176.0 ? leather : p.y < 1584.0 ? metal : 0.0;
        if (p.y < 1384.0) return 0.0;
        if (p.y < 1584.0)       // iron dog, its teeth; skull, tin mask; skull, sabre; swords, horns; hide, its frame; machine, iron
            return p.x < 685.0 ? (n == 1 || n == 2 ? bone : n == 4 ? leather : metal) : n == 0 || n == 3 ? bone : n == 4 ? wood : metal;
        return p.x < 420.0 && n == 5 ? leather : 0.0;                                                        // cables and collar; the others have cord there
    }
    if (layout_ >= 37 && layout_ <= 42)   // Stone Rats, Swamp Ninjas, Black Dragon Ninjas, Red Sabres, Band of Bones, Berserkers
    {
        int n = layout_ - 37;
        if (p.x > 1712.0)   // what hangs from the bar and the pole
        {
            if (p.y < 648.0)    // tails; reeds; coins; blade shards; bone chime; claws. Below them the cord
                return p.y > 500.0 ? 0.0 : n == 0 ? leather : n == 1 ? wood : n == 2 || n == 3 ? metal : bone;
            if (p.y < 1176.0)   // stone hammer; sword in its sheath; collecting box; mask; jaw; split helmet
                return n == 3 ? leather : n == 5 ? metal : wood;
            if (p.y < 1584.0)   // dead rats; spider; paper lantern; paint pot; drum; paw
                return n == 3 ? metal : n == 1 || n == 4 ? leather : 0.0;
            return 0.0;
        }
        if (p.x > 1384.0) return p.y < 648.0 ? wood : p.y < 1176.0 ? leather : p.y < 1584.0 ? metal : 0.0;
        if (p.y < 1384.0) return 0.0;
        if (p.y < 1584.0)       // rat skull, spikes; mask, filters; dragon, its horns; sabre, bands; Shek skull, its horns; bands, axe
            return p.x < 685.0 ? (n == 0 || n == 4 ? bone : n == 1 ? leather : metal) : n == 2 || n == 4 ? bone : metal;
        return p.x < 420.0 && n == 1 ? leather : 0.0;                                                        // the mask's hose; the others have cord there
    }
    if (layout_ >= 31 && layout_ <= 36)   // Dust Bandits, Nomads, Mercenary Guild, Manhunters, Rebel Farmers, Sand Ninjas
    {
        int n = layout_ - 31;
        if (p.x > 1712.0)   // what hangs from the bar and the pole
        {
            if (p.y < 648.0)    // rags; strap and bells; contracts; rope; sheaf; throwing knives
                return n == 1 ? (p.y > 336.0 ? metal : 0.0) : n == 5 ? (p.y < 520.0 ? metal : 0.0) : 0.0;
            if (p.y < 1176.0)   // chopper; water skin; pay chest; leg trap; seed sack; stolen bag
                return n == 0 || n == 3 ? metal : n == 2 ? wood : n == 4 ? 0.0 : leather;
            if (p.y < 1584.0)   // meat; bedroll; horn; sack hood; flail; splinted arm
                return n == 0 ? leather : n == 2 || n == 5 ? bone : n == 4 ? wood : 0.0;
            return 0.0;
        }
        if (p.x > 1384.0) return p.y < 648.0 ? wood : p.y < 1176.0 ? leather : p.y < 1584.0 ? metal : 0.0;
        if (p.y < 1384.0) return 0.0;
        if (p.y < 1584.0) return n == 1 ? (p.x < 685.0 ? bone : 0.0) : n == 4 && p.x > 685.0 ? 0.0 : metal;  // helmet, spikes; skull, cord; shield, sword; catcher; fork, hat; star
        if (p.x < 420.0) return n == 1 ? bone : n == 2 ? wood : 0.0;                                        // sacking and cord; the ram's horns; hilt and shield's back
        return p.x > 720.0 && n == 2 ? metal : 0.0;                                                          // the others have cord instead of rings
    }
    if (layout_ == 27)   // Fishmen
    {
        if (p.x < 1304.0 && p.y < 1304.0) return 0.0;                                                       // the net
        if (p.y > 1676.0) return p.x < 512.0 ? bone : p.x < 1280.0 ? leather : wood;                        // the skull, a fish, seaweed
        if (p.y > 1304.0) return leather;                                                                   // fish
        if (p.y < 640.0) return p.x < 1750.0 ? wood : 0.0;                                                  // driftwood; the net bunched on it
        return p.x > 1676.0 ? 0.0 : p.y < 970.0 ? leather : metal;
    }
    if (layout_ == 6)   // Beep
    {
        if (p.x > 1712.0) return p.y < 1176.0 ? metal : 0.0;   // the small Agnu; below it sacking and wheat
        if (p.x > 1384.0) return p.y < 648.0 ? wood : p.y < 1176.0 ? leather : p.y < 1584.0 ? metal : 0.0;
        if (p.y < 1384.0) return 0.0;
        if (p.y < 1584.0) return wood;                         // the head on the pole, the small Beep and the sword
        return p.x > 720.0 || (p.x < 420.0 && (p.y < 1835.0 || p.x < 209.0)) ? metal : 0.0;
    }
    if (layout_ == 7)   // Mad Claude-Lon
    {
        if (p.x > 1712.0) return p.y < 906.0 ? metal : p.y < 1176.0 ? (p.x < 1880.0 ? wood : metal) : p.y > 1592.0 && p.x < 1874.0 ? wood : 0.0;   // throne, abacus, beads
        if (p.x > 1384.0) return p.y < 648.0 ? wood : p.y < 1176.0 ? leather : p.y < 1584.0 ? metal : 0.0;
        if (p.y < 1384.0) return 0.0;
        if (p.y < 1584.0) return metal;                        // the heads, the crowns and the lenses
        return p.x > 720.0 ? metal : 0.0;
    }
    if (layout_ >= 8 && layout_ <= 10)   // Wandering Moon, Lone Swordsman, Old Tape
    {
        if (p.x > 1712.0)   // what hangs from the bar and the pole
        {
            if (layout_ == 8) return p.y < 648.0 ? metal : p.y > 1184.0 && p.y < 1584.0 ? wood : 0.0;    // tin moons, the lantern's paper
            if (layout_ == 9) return p.y > 656.0 && p.y < 1584.0 ? wood : 0.0;                            // the gourd
            return p.y < 912.0 ? metal : p.y > 1600.0 && p.x < 1880.0 ? metal : 0.0;                      // loudspeaker, headphones
        }
        if (p.x > 1384.0) return p.y < 648.0 ? (layout_ == 8 ? wood : layout_ == 9 ? 0.0 : metal) : p.y < 1176.0 ? leather : p.y < 1584.0 ? metal : 0.0;
        if (p.y < 1384.0) return 0.0;
        if (p.y < 1584.0) return layout_ == 8 && p.x < 685.0 ? bone : metal;                              // the moon; blade, guard, loudspeaker, aerials
        return p.x > 720.0 || (layout_ == 10 && p.x < 420.0) ? metal : 0.0;                               // the cassette is smooth too
    }
    if (layout_ >= 11 && layout_ <= 13)   // Beak Thing, Bonedog, Triquetra
    {
        if (p.x > 1712.0)   // what hangs from the bar and the pole
        {
            if (p.y < 648.0) return layout_ == 11 ? bone : layout_ == 12 ? leather : metal;                 // eggs; the collar; three rings
            if (p.y < 1176.0) return layout_ == 11 ? 0.0 : metal;                                           // tag and spikes; bells
            if (p.y < 1584.0) return layout_ == 11 ? bone : layout_ == 12 ? leather : 0.0;                  // claws; ears
            return layout_ == 12 && p.x < 1880.0 ? metal : 0.0;                                             // the chain; cords and rags hold nothing
        }
        if (p.x > 1384.0) return p.y < 648.0 ? wood : p.y < 1176.0 ? leather : p.y < 1584.0 ? metal : 0.0;
        if (p.y < 1384.0) return 0.0;
        if (p.y < 1584.0 || p.x < 420.0) return layout_ == 13 ? metal : bone;                              // skulls, jaws, spine; the woven knot
        return p.x > 720.0 ? metal : 0.0;
    }
    if (layout_ == 17)   // Thorn Cross
    {
        if (p.x > 1712.0) return p.y < 648.0 ? wood : 0.0;                                                  // the thorn twigs; cords and the rag hold nothing
        if (p.x > 1384.0) return p.y < 648.0 ? wood : p.y < 1176.0 ? leather : p.y < 1584.0 ? metal : 0.0;
        if (p.y < 1384.0) return 0.0;
        if (p.y < 1584.0) return p.x < 685.0 ? wood : 0.0;                                                   // the two branches; the rope round them
        return p.x < 420.0 ? wood : p.x > 720.0 ? metal : 0.0;                                               // their thorns
    }
    if (layout_ >= 28 && layout_ <= 30)   // Flotsam Ninjas, Reavers, Skin Bandits
    {
        if (p.x > 1712.0)   // what hangs from the bar and the pole
        {
            if (p.y < 648.0) return layout_ == 28 ? 0.0 : layout_ == 29 ? metal : leather;                  // scarf; chain and hook; strips of skin
            if (p.y < 1176.0) return layout_ == 29 ? metal : leather;                                       // holy book; helmet; hand
            if (p.y < 1584.0) return layout_ == 28 ? wood : metal;                                          // bamboo alarm; spiked ball; knife
            return 0.0;
        }
        if (p.x > 1384.0) return p.y < 648.0 ? (layout_ == 30 ? metal : wood) : p.y < 1176.0 ? leather : p.y < 1584.0 ? metal : 0.0;
        if (p.y < 1384.0) return 0.0;
        if (p.y < 1584.0) return layout_ == 30 && p.x > 685.0 ? leather : metal;                            // burnt flame, sword; crown, cleaver; neck, sewn-on face
        if (p.x < 420.0) return layout_ == 28 ? 0.0 : layout_ == 29 ? leather : metal;                      // cord of the grip; leather grip; the Skeleton's head
        return p.x > 720.0 && layout_ == 29 ? metal : 0.0;                                                  // the other two have cord instead of rings
    }
    if (layout_ >= 24 && layout_ <= 26)   // Crab Raiders, Cannibals, Second Empire
    {
        if (p.x > 1712.0)   // what hangs from the bar and the pole
        {
            if (p.y < 648.0) return layout_ == 26 ? leather : bone;                                         // shells; filed teeth; cables
            if (p.y < 1176.0) return layout_ == 24 ? bone : layout_ == 25 ? leather : metal;                // small crab; ribs; number plates
            if (p.y < 1584.0) return layout_ == 24 ? 0.0 : metal;                                           // wicker trap; pot; lamp
            return 0.0;
        }
        if (p.x > 1384.0) return p.y < 648.0 ? (layout_ == 26 ? metal : wood) : p.y < 1176.0 ? leather : p.y < 1584.0 ? metal : 0.0;
        if (p.y < 1384.0) return 0.0;
        if (p.y < 1584.0) return layout_ == 26 ? metal : layout_ == 24 || p.x < 685.0 ? bone : 0.0;         // claw and its teeth; bones, bloody cord; gear, eyes
        if (p.x < 420.0) return layout_ == 26 ? metal : bone;                                               // barnacles; the skull; the Skeleton's head
        return p.x > 720.0 && layout_ == 26 ? metal : 0.0;                                                  // the other two have cord instead of rings
    }
    if (layout_ >= 21 && layout_ <= 23)   // Slave Traders, Anti-Slavers, Western Hive
    {
        if (p.x > 1712.0)   // what hangs from the bar and the pole
        {
            if (p.y < 648.0) return layout_ == 21 ? leather : layout_ == 23 ? bone : 0.0;                   // the whip; the poster; shed plates
            if (p.y < 1176.0) return layout_ == 23 ? 0.0 : metal;                                           // keys; cut shackles; trade goods
            if (p.y < 1584.0) return layout_ == 21 ? metal : 0.0;                                           // shackles; red cloth round the pole; the cocoon
            return 0.0;
        }
        if (p.x > 1384.0) return p.y < 648.0 ? (layout_ == 23 ? bone : wood) : p.y < 1176.0 ? leather : p.y < 1584.0 ? metal : 0.0;
        if (p.y < 1384.0) return 0.0;
        if (p.y < 1584.0) return layout_ == 23 ? leather : metal;                                           // collar, bands; fist, chain; wax
        if (p.x < 420.0) return layout_ == 23 ? bone : metal;                                               // the coin; feelers and spurs
        return p.x > 720.0 && layout_ == 21 ? metal : 0.0;                                                  // the other two have cord instead of rings
    }
    if (layout_ >= 18 && layout_ <= 20)   // Swamp Hounds, Traders Guild, Tech Hunters
    {
        if (p.x > 1712.0)   // what hangs from the bar and the pole
        {
            if (p.y < 648.0) return layout_ == 20 ? metal : 0.0;                                            // hemp; papers; the Skeleton's head
            if (p.y < 1176.0) return layout_ == 18 ? bone : layout_ == 19 ? leather : 0.0;                  // jaws; wax seals; rolled plans
            if (p.y < 1584.0) return layout_ == 18 ? wood : layout_ == 19 ? leather : 0.0;                  // the clay jug; the purse; rope
            return 0.0;
        }
        if (p.x > 1384.0) return p.y < 648.0 ? (layout_ == 20 ? metal : wood) : p.y < 1176.0 ? leather : p.y < 1584.0 ? metal : 0.0;
        if (p.y < 1384.0) return 0.0;
        if (p.y < 1584.0) return layout_ != 18 ? metal : p.x < 685.0 ? wood : bone;                         // tied sticks, the gnawed bone; scales, bands; couplings, glass
        if (p.x < 420.0) return layout_ == 18 ? bone : metal;                                               // the hound's skull; the coin; the gear
        return p.x > 720.0 && layout_ != 18 ? metal : 0.0;                                                  // the Hounds have rope instead of rings
    }
    if (layout_ >= 14 && layout_ <= 16)   // Crossed Cleavers, Bloody Hand, Empty Bowl
    {
        if (p.x > 1712.0)   // what hangs from the bar and the pole
        {
            if (p.y < 648.0) return layout_ == 14 ? leather : layout_ == 15 ? metal : 0.0;                  // meat; the knife; the sack
            if (p.y < 1176.0) return layout_ == 16 ? bone : leather;                                        // sausages; its grip; the fish
            if (p.y < 1584.0) return layout_ == 14 ? metal : 0.0;                                           // the hook
            return layout_ == 14 && p.x < 1880.0 ? leather : 0.0;                                           // the strop; cords and bandage hold nothing
        }
        if (p.x > 1384.0) return p.y < 648.0 ? (layout_ == 15 ? 0.0 : wood) : p.y < 1176.0 ? leather : p.y < 1584.0 ? metal : 0.0;
        if (p.y < 1384.0) return 0.0;
        if (p.y < 1584.0) return p.x < 685.0 ? (layout_ == 14 ? wood : layout_ == 15 ? metal : bone) : layout_ == 14 ? metal : layout_ == 15 ? bone : wood;
        if (p.x < 420.0) return layout_ == 16 ? wood : metal;                                               // the cleavers, the hand; the bowl
        return p.x > 720.0 ? metal : 0.0;
    }
    return 0.0;
}

float speck(ivec3 c)
{
    // A number from 0 to 1 for each cell of a grid, always the same one.
    uvec3 u = uvec3(c + 4096) * uvec3(1597334673u, 3812015801u, 2798796415u);
    uint h = u.x ^ u.y ^ u.z;
    h = (h ^ (h >> 15u)) * 2246822519u;
    h = (h ^ (h >> 13u)) * 3266489917u;
    return float((h ^ (h >> 16u)) >> 8u) / 16777215.0;
}

float cloud(vec3 p)
{
    ivec3 c = ivec3(floor(p));
    vec3 f = fract(p);
    f = f * f * (3.0 - 2.0 * f);
    vec4 low = vec4(speck(c), speck(c + ivec3(1, 0, 0)), speck(c + ivec3(0, 1, 0)), speck(c + ivec3(1, 1, 0)));
    vec4 high = vec4(speck(c + ivec3(0, 0, 1)), speck(c + ivec3(1, 0, 1)), speck(c + ivec3(0, 1, 1)), speck(c + ivec3(1, 1, 1)));
    vec4 m = mix(low, high, f.z);
    return mix(mix(m.x, m.y, f.x), mix(m.z, m.w, f.x), f.y);
}

float spatter(vec3 p, float share)
{
    // Round drops, at most one in each cell, in the given share of the cells; 1 in the middle, 0 at the edge.
    ivec3 c = ivec3(floor(p));
    if (speck(c + 17) > share) return 0.0;
    float r = mix(0.12, 0.32, speck(c + 91));
    vec3 at = vec3(speck(c + 31), speck(c + 47), speck(c + 63)) * (1.0 - 2.0 * r) + r;
    return 1.0 - smoothstep(0.55 * r, r, length(fract(p) - at));
}

// How much blood lies at a place (0 to 1, above 0.5 thick): patches with ragged edges, and drops round them.
float blood_(vec3 bind, float amount, int pattern)
{
    vec3 p = bind + vec3(7.3, 3.1, 5.7) * float(pattern);
    float fine = cloud(p * 3.4 + 23.0), finest = cloud(p * 8.0 + 37.0);
    float h = 0.30 * cloud(p * 0.7) + 0.34 * cloud(p * 1.5 + 11.0) + 0.22 * fine + 0.14 * finest;
    float edge = mix(0.72, 0.48, pow(amount, 0.7));
    float soaked = smoothstep(edge - 0.02, edge + 0.17, h);
    vec3 q = p + 0.22 * vec3(fine, finest, fine);   // no drop is quite round
    float drops = max(spatter(q * 1.9, 0.4 * amount), 0.8 * spatter(q * 3.8 + 5.0, 0.35 * amount));
    return clamp(max(soaked, 0.6 * drops) * min(1.0, amount * 6.0), 0.0, 1.0);
}

void hookSurface(inout vec3 albedo, inout float gloss, inout float metal, inout float alpha, vec2 uv, vec4 meshColour, vec3 bind)
{
    float wet = clamp(meitouCharacterValue.y, 0.0, 1.0), blood = clamp(meitouCharacterValue.z, 0.0, 1.0);
    if (wet <= 0.0 && blood <= 0.0) return;
    int which = int(meitouCharacterValue.x + 0.5);
    float film = holds(fract(uv) * 2048.0, which & 127);
    if (blood > 0.0)
    {
        float lies = blood_(bind, blood, which >> 7);
        uint c = uint(meitouCharacterValue.w + 0.5);
        vec3 tint = vec3(float(c >> 16u & 255u), float(c >> 8u & 255u), float(c & 255u)) / 255.0;
        // Cloth, rope and leather take it in: the weave and the picture stay to be seen, dyed and darkened. On wood, bone and metal it lies on top.
        vec3 dye = tint / max(max(tint.r, max(tint.g, tint.b)), 0.05);
        vec3 stained = mix(albedo * mix(dye, vec3(1.0), 0.1) * 0.65, tint * 0.35, 0.25) * mix(1.0, 0.5, smoothstep(0.25, 0.95, lies));
        float top = smoothstep(0.6, 0.85, film) * smoothstep(0.1, 0.4, lies);
        albedo = mix(mix(albedo, stained, smoothstep(0.0, 0.45, lies)), tint * 0.25, top * 0.85);
        metal *= 1.0 - top;
        gloss = mix(gloss, 0.7, top);
    }
    gloss = max(gloss, 0.45 * film * wet);
    albedo *= 1.0 - 0.15 * wet;
}
