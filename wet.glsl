// Rain and blood on the banners.
// Rain: the game wets every worn item itself, but it takes a whole banner for cloth, which soaks the water up and holds few drops. Here the pole, the
// metal, the bone and the leather get the smooth face that wet wood and metal have, so that the game's drops stand on them, and the wet cloth goes a
// little darker.
// Blood: the game lays a wearer's blood round the body by the way a surface faces, which on a flat cloth gives upright stripes. Banners are taken out of
// that (BannerSlot.dll, BannerBlood); here their blood lies in uneven patches and spatters fixed to the place on the banner, so it moves with the cloth.
// meitouCharacterValue (BannerSlot.dll, RainLook): x which picture layout the banner has (1 to 5) plus 8 times the pattern of its stains (0 to 31),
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
        if (p.x > 1672.0) return p.y < 600.0 ? wood : p.y < 920.0 ? leather : p.y < 1160.0 ? metal : p.y > 1400.0 && p.y < 1660.0 ? metal : 0.0;
        return p.y > 1880.0 ? metal : 0.0;
    }
    if (layout_ == 3)   // United Cities
    {
        if (p.x > 1500.0) return p.y < 420.0 ? 0.0 : p.y < 1140.0 || p.y > 1560.0 || p.x > 1774.0 ? metal : 0.0;
        if (p.x > 956.0) return p.y < 900.0 ? wood : p.y < 1320.0 ? leather : p.y < 1680.0 ? metal : 0.0;
        return 0.0;
    }
    if (layout_ == 4)   // Shek Kingdom
    {
        if (p.y < 1134.0) return 0.0;
        if (p.y < 1564.0) return p.x < 585.0 ? wood : p.x < 1170.0 ? bone : p.x < 1755.0 ? leather : bone;
        return p.x < 409.0 ? metal : p.x < 819.0 ? 0.0 : p.x < 1433.0 ? metal : bone;
    }
    if (layout_ == 5)   // Fogmen
    {
        if (p.y < 560.0) return p.x < 640.0 ? wood : p.x < 1152.0 ? leather : p.x < 1536.0 ? metal : 0.0;
        return p.y < 1640.0 ? bone : leather;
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
    float film = holds(fract(uv) * 2048.0, which & 7);
    if (blood > 0.0)
    {
        float lies = blood_(bind, blood, which >> 3);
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
