// Batware's animated backgrounds. Compiled ahead of time by tools/shaders/build.sh into assets/shaders.bin.
// Each PS_ function draws one background; PS_Compose puts the window's own drawing on top.

cbuffer Params : register(b0)
{
    float2 Res;   float Time;   float Zoom;      // Zoom: 1 is normal, bigger shows more detail
    float4 A;     // main color,   w: strength (0-1)
    float4 B;     // second color, w: mouse reaction (0-1)
    float4 C;     // third color,  w: seed
    float4 Base;  // darkest color
    float2 Mouse; float MouseSpeed; float Extra; // Mouse in height units, like p below
    float4 Rip[6]; // clicks: x, y, seconds ago, strength
};
Texture2D Media : register(t0);
SamplerState Lin : register(s0);

struct V { float4 pos : SV_Position; float2 uv : TEXCOORD0; };
V VS_Full(uint id : SV_VertexID) { V o; o.uv = float2((id << 1) & 2, id & 2); o.pos = float4(o.uv * float2(2, -2) + float2(-1, 1), 0, 1); return o; }

static const float PI = 3.14159265;
float h1(float2 p) { float3 q = frac(p.xyx * .1031); q += dot(q, q.yzx + 33.33); return frac((q.x + q.y) * q.z); }
float2 h2(float2 p) { float3 q = frac(p.xyx * float3(.1031, .1030, .0973)); q += dot(q, q.yzx + 33.33); return frac((q.xx + q.yz) * q.zy); }
float2x2 rot(float a) { float s, c; sincos(a, s, c); return float2x2(c, -s, s, c); }
float n2(float2 p) { float2 i = floor(p), f = p - i; f = f * f * f * (f * (f * 6 - 15) + 10); return lerp(lerp(h1(i), h1(i + float2(1, 0)), f.x), lerp(h1(i + float2(0, 1)), h1(i + 1), f.x), f.y); }
static const float2x2 M = float2x2(1.6, 1.2, -1.2, 1.6);
float fbm(float2 p, int oct) { float s = 0, a = .5; [loop] for (int i = 0; i < oct; i++) { s += a * n2(p); p = mul(M, p) + 7.3; a *= .5; } return s; }
float2 P(V i) { return i.uv * float2(Res.x / Res.y, 1); }
float2 Centered(V i) { return (i.uv - .5) * float2(Res.x / Res.y, 1); }
float2 Pull(float2 p, float amount) { float2 d = p - Mouse; return -d * exp(-dot(d, d) * 9) * amount * B.w; }
// rings that spread from each click; returns the slope
float2 Rings(float2 p)
{
    float2 s = 0;
    [loop] for (int k = 0; k < 6; k++)
    {
        float4 r = Rip[k]; if (r.w <= 0) continue;
        float2 d = p - r.xy; float l = max(length(d), 1e-3), w = l - r.z * .55;
        s += d / l * sin(w * 58) * exp(-w * w * 130) * r.w * exp(-r.z * 1.7);
    }
    return s;
}
float4 Out(float3 c) { return float4(max(0, lerp(Base.rgb, c, A.w)), 1); }

// ------------------------------------------------------------------ space

float4 PS_Nebula(V i) : SV_Target
{
    float2 p = Centered(i) * 1.55 * Zoom, m = P(i); float t = Time * .035;
    p += Pull(m, .35) + Rings(m) * .05;
    float2 q = float2(fbm(p + t, 5), fbm(p + float2(5.2, 1.3) - t * .8, 5));
    float2 r = float2(fbm(p + 2.7 * q + float2(1.7, 9.2) + t * 1.3, 5), fbm(p + 2.7 * q + float2(8.3, 2.8) - t, 5));
    float d = fbm(p + 2.5 * r, 6);
    float cloud = smoothstep(.28, .92, d + (r.x - .5) * .5), core = pow(saturate(d * 1.25 - .2), 4);
    float dust = smoothstep(.42, .75, fbm(p * 2.1 - q * 2 + 11, 5));
    float3 c = lerp(B.rgb, A.rgb, smoothstep(.3, .72, r.x));
    c = lerp(c, C.rgb, smoothstep(.45, .85, q.y) * .75);
    float3 col = Base.rgb + c * cloud * .62 + (c * .6 + .4) * core * 1.15;
    col *= lerp(1, .28, dust * (1 - core));
    return Out(col);
}

float4 PS_Galaxy(V i) : SV_Target
{
    float2 p = Centered(i) - float2(.18, .04); float2 m = P(i);
    p += Pull(m, .12) + Rings(m) * .02;
    p = mul(rot(-.42), p) * Zoom; p.y *= 2.1;
    float l = length(p), a = atan2(p.y, p.x), t = Time * .03;
    float sp = a + log(l + .06) * 2.6 + t * 2;
    float2 np = float2(cos(sp), sin(sp)) * (1 + l * 1.5);
    float n = fbm(np * 2.2 + l * 3, 5), fine = fbm(float2(cos(sp * 1) , sin(sp * 1)) * 7 * (l + .3) + 4, 4);
    float arm = pow(.5 + .5 * cos(sp * 2), 2.2) * (0.35 + n * 1.1);
    float fall = exp(-l * 2.3), core = exp(-l * 9) * 1.5 + exp(-l * 24) * 1.4;
    float dust = smoothstep(.42, .68, fine) * smoothstep(.05, .3, l) * .75;
    float3 c = lerp(A.rgb, B.rgb, smoothstep(.1, .75, l + (n - .5) * .4));
    float3 col = Base.rgb + c * arm * fall * 1.25 * (1 - dust) + C.rgb * pow(saturate(fine * 1.2 - .25), 6) * fall * 3;
    col += lerp(A.rgb, float3(1, .95, .88), .72) * core;
    col += c * fall * .12;
    return Out(col);
}

float4 PS_Stars(V i) : SV_Target
{
    float2 p = Centered(i), m = P(i) ; float3 col = Base.rgb;
    float2 c0 = (Mouse - float2(Res.x / Res.y, 1) * .5) * .35 * B.w; p -= c0;
    col += A.rgb * .16 * exp(-dot(p, p) * 5) + B.rgb * .07 * exp(-length(p - .4) * 2.4);
    float t = Time * .05;
    [loop] for (int k = 0; k < 9; k++)
    {
        float z = frac(k / 9.0 + t), s = lerp(13, .35, z) * Zoom;
        float2 q = mul(rot(k * 1.7), p) * s + k * 17.3; float2 id = floor(q), f = q - id; float2 o = h2(id);
        float2 c = .18 + .64 * o, d = f - c; float2 dir = normalize(p + 1e-4); dir = mul(rot(k * 1.7), dir);
        float along = dot(d, dir), side = length(d - dir * along), len = .02 + .10 * z * z;
        float b = smoothstep(.030, 0, side) * smoothstep(len, 0, abs(along)) * smoothstep(0, .25, z) * smoothstep(1, .86, z) * step(.45, o.x);
        col += b * lerp(lerp(A.rgb, B.rgb, o.y), 1, .55) * (.35 + z);
    }
    return Out(col);
}

// ------------------------------------------------------------------ the north

// sharp mountain tops
float peaks(float x, float s) { float v = 0, a = .55; [loop] for (int i = 0; i < 6; i++) { float n = 1 - abs(2 * n2(float2(x + s, s * 3.1)) - 1); v += a * n * n; x = x * 2.03 + 1.7; a *= .46; } return v; }
float ridge(float x, float s) { return fbm(float2(x * 1.7 + s, s), 6) * .5 + n2(float2(x * .6 + s * 2, 3)) * .5; }
float3 Lights(float2 p, float t)
{
    float3 c = 0;
    [loop] for (int k = 0; k < 3; k++)
    {
        float s = k * 2.7; float x = p.x * (1.1 + k * .35) + s;
        float w = (fbm(float2(x * .8 + t * (.6 - k * .13), t * .5 + s), 4) - .5) * .85 + .02 * sin(x * 6 + t * 3);
        float y = p.y - (.30 + k * .075) - w * .55;            // height above this curtain's lower edge
        float rays = .45 + .55 * n2(float2(x * 15 + w * 9, t * 1.6 + s)) * (.6 + .4 * n2(float2(x * 41, t * 3)));
        float body = smoothstep(-.012, .03, y) * exp(-max(y, 0) * (5.2 - k)) * rays;
        float on = smoothstep(.25, .75, fbm(float2(x * .5 - t * .4, s + t * .3), 3));
        c += lerp(lerp(A.rgb, B.rgb, saturate(y * 4)), C.rgb, saturate(y * 3 - .75)) * body * on * (1.35 - k * .25);
    }
    return c;
}
float4 PS_Aurora(V i) : SV_Target
{
    float2 uv = i.uv, p = float2(P(i).x * Zoom, 1 - uv.y), m = P(i); float t = Time * .10; float hor = .20;
    float2 slope = Rings(m); bool water = p.y < hor; float2 q = p; float k = 1;
    if (water) { float dy = hor - p.y; q.y = hor + dy * 1.15; q.x += (n2(float2(p.x * 9, dy * 60 - Time * .6)) - .5) * .03 * (1 + dy * 6) + slope.x * .06; q.y += slope.y * .06; k = .55 * exp(-dy * 2.2); }
    q.x += Pull(m, .10).x;
    float3 sky = Base.rgb * lerp(1.5, .7, q.y) + A.rgb * .05 * exp(-abs(q.y - hor) * 7), col = sky + Lights(q, t);
    float far = hor - .015 + peaks(q.x * 1.9, 4) * .17, near_ = hor - .045 + peaks(q.x * 1.25, 9.1) * .30 * smoothstep(.12, 1.0, abs(q.x - Res.x / Res.y * .5 * Zoom) * 1.5);
    col = lerp(col, Base.rgb * .85 + A.rgb * .035, smoothstep(.004, 0, q.y - far));
    col = lerp(col, Base.rgb * .38, smoothstep(.003, 0, q.y - near_));
    if (water) col = Base.rgb * .35 + col * k + A.rgb * .02;
    return Out(col);
}

float4 PS_Snow(V i) : SV_Target
{
    float2 p = P(i), m = p; float up = 1 - i.uv.y;
    float3 col = Base.rgb * lerp(.75, 1.6, i.uv.y) + A.rgb * .10 * exp(-pow(length(p - float2(Res.x / Res.y * .72, .24)) * 1.9, 2)) ;
    col += lerp(A.rgb, 1, .6) * smoothstep(.052, .046, length(p - float2(Res.x / Res.y * .72, .24))) * .22;
    [loop] for (int r = 0; r < 3; r++) { float h = .20 - r * .09 + peaks(p.x * (1.5 - r * .25), 3.3 + r * 5) * (.34 - r * .07); float3 rock = lerp(Base.rgb * 1.5 + B.rgb * .16, Base.rgb * .5, r / 2.0); rock += lerp(A.rgb, 1, .4) * (.10 - r * .035) * smoothstep(.16, .0, h - up) * smoothstep(.12, .3, h); col = lerp(col, rock, smoothstep(.004, 0, up - h)); col += A.rgb * .035 * exp(-abs(up - (.16 - r * .07)) * 13); }
    float2 wind = float2(.05 * sin(Time * .13) + .04, 0);
    [loop] for (int k = 0; k < 8; k++)
    {
        float s = (3 + k * 2.2) * Zoom, sp = .34 / (1 + k * .22); float2 q = p; q -= Pull(m, .5) * (1.0 / (1 + k * .3));
        q = q * s + float2(k * 7.7 - Time * wind.x * s, -Time * sp * s * .55); q.x += sin(q.y * .9 + Time * .5 + k) * .22;
        float2 id = floor(q), f = q - id; float2 o = h2(id + k * 31); float rad = .035 + .05 * o.y; float d = length(f - (.2 + .6 * o));
        col += smoothstep(rad, rad * (k < 2 ? .0 : .45), d) * (k < 2 ? .22 : .62) * step(.28, o.x) * lerp(1, A.rgb, .25) / (1 + k * .10);
    }
    return Out(col);
}

// ------------------------------------------------------------------ liquids

float mh(float2 p, float t) { float2 q = float2(fbm(p + t * .7, 4), fbm(p + float2(3.1, 7.7) - t * .6, 4)); return fbm(p + 2.6 * q + t * .3, 4) + .28 * sin((q.x - q.y) * 9 + t * 2); }
float4 PS_Metal(V i) : SV_Target
{
    float2 p = P(i) * 1.25 * Zoom, m = P(i); float t = Time * .06; p += Pull(m, .5) + Rings(m) * .05;
    float e = .012, h = mh(p, t); float2 g = float2(mh(p + float2(e, 0), t) - h, mh(p + float2(0, e), t) - h) / e;
    float3 n = normalize(float3(-g * .55, 1)); float3 r = reflect(float3(0, 0, -1), n);
    float sky = .5 + .5 * r.y, band = .5 + .5 * sin(r.y * 7 + r.x * 3.4 + h * 3), edge = pow(1 - n.z, 1.6);
    float3 col = lerp(Base.rgb * .5, A.rgb * .62, smoothstep(.1, .95, sky * .5 + band * .5));
    col = lerp(col, B.rgb * .75, smoothstep(.55, 1, band) * .55);
    float3 L = normalize(float3(.45, .7, .55)), L2 = normalize(float3(-.7, -.2, .6));
    col += lerp(C.rgb, 1, .65) * pow(saturate(dot(r, L)), 26) * .95 + C.rgb * pow(saturate(dot(r, L2)), 9) * .32;
    col += A.rgb * edge * .25; col *= lerp(.45, 1.05, smoothstep(.0, .55, h));
    return Out(col);
}

float4 PS_Ink(V i) : SV_Target
{
    float2 p = P(i) * 1.1 * Zoom, m = P(i); float t = Time * .045;
    float2 d = m - Mouse; float sw = exp(-dot(d, d) * 7) * B.w * (.9 + MouseSpeed * 1.5); p += mul(rot(sw * 1.4), d) * sw * .5 + Rings(m) * .10;
    [loop] for (int k = 1; k < 6; k++) { p.x += .34 / k * sin(k * 2.1 * p.y + t * 3 + k * 1.3) ; p.y += .34 / k * cos(k * 1.9 * p.x - t * 2.4 + k * 2.1); }
    float a = fbm(p * 1.5 + t, 5), b = fbm(p * 2.2 - t + 9, 5), v = smoothstep(.36, .72, a), w = smoothstep(.45, .8, b);
    float vein = pow(1 - abs(a - b) * 2, 9);
    float3 col = Base.rgb * .7 + A.rgb * v * v * .62 + B.rgb * w * w * .55 * (1 - v * .5) + C.rgb * vein * .20 * (v + w);
    return Out(col);
}

float caust(float2 p, float t)
{
    float2 q = p; float c = 1;
    [loop] for (int k = 0; k < 5; k++) { float u = t * (1 - 3.5 / (k + 1)); q = p + float2(cos(u - q.x) + sin(u + q.y), sin(u - q.y) + cos(u + q.x)); c += 1 / length(float2(p.x / (sin(q.x + u) * 200), p.y / (cos(q.y + u) * 200))); }
    c = 1.17 - pow(c / 5, 1.4); return pow(abs(c), 8);
}
float4 PS_Water(V i) : SV_Target
{
    float2 p = P(i), m = p; float t = Time * .35; float2 s = Rings(m), d = m - Mouse;
    s += normalize(d + 1e-4) * sin(length(d) * 52 - Time * 7) * exp(-dot(d, d) * 40) * saturate(MouseSpeed * 2.2) * B.w * .8;
    float2 q = p + s * .045 + (float2(n2(p * 3 + t * .4), n2(p * 3 + 7 - t * .4)) - .5) * .06 + (float2(fbm(p * 1.1 + t * .05, 3), fbm(p * 1.1 + 5.3 - t * .04, 3)) - .5) * .75;
    float c1 = caust(fmod(q * 7.5 * Zoom, 6.28318) - 250, t + 23), depth = lerp(1.15, .5, i.uv.y) * (.75 + .5 * fbm(p * 1.3 + t * .06, 4));
    float3 col = Base.rgb * .7 + lerp(B.rgb, A.rgb, depth * .75) * .30 * depth;
    col += lerp(A.rgb, 1, .35) * c1 * .55 * (.35 + depth * .6);
    col += lerp(C.rgb, 1, .5) * saturate(s.x + s.y) * .32;
    float ray = pow(saturate(fbm(float2(p.x * 3.2 - p.y * 1.1 + t * .12, t * .1), 4) * 1.5 - .35), 3) * (1 - i.uv.y); col += A.rgb * ray * .28;
    return Out(col);
}

float4 PS_Flow(V i) : SV_Target
{
    float2 p = P(i), m = p; p += Pull(m, .32) + Rings(m) * .03; float t = Time * .16; float3 col = Base.rgb * .85;
    float bend = (n2(float2(p.x * .9 + t * .4, t * .3)) - .5) * .5;
    [loop] for (int k = 0; k < 26; k++)
    {
        float u = k / 25.0, x = p.x * 1.6 * Zoom;
        float y = .5 + bend + (u - .5) * (.55 + .4 * sin(x * .8 + t * .7)) * (.55 + .45 * sin(x * 1.3 - t + 1)) + .10 * sin(x * 2.1 + t * 1.6 + u * 3.6) + .05 * sin(x * 4.3 - t * 1.1 + u * 7);
        float d = abs(p.y - y); float3 c = lerp(lerp(A.rgb, B.rgb, u), C.rgb, pow(.5 + .5 * sin(x * .7 + u * 4 + t), 3) * .7);
        col += c * (.0016 / (d + .0022) * .32 + exp(-d * 24) * .030) * (.4 + .6 * sin(u * PI));
    }
    return Out(col);
}

float4 PS_Silk(V i) : SV_Target
{
    float2 p = P(i) * .9 * Zoom, m = P(i); p += Pull(m, .35) + Rings(m) * .04; float t = Time * .08;
    p = mul(rot(.5), p); float w = fbm(p * 1.5 + t, 4) * 3.4 + sin(p.x * 2.8 + t * 2) * .35;
    float f = sin((p.y * 3.4 + w) * 3.6 + sin(p.x * 1.4 - t) * 1.2), e = .01;
    float f2 = sin(((p.y + e) * 3.4 + w) * 3.6 + sin(p.x * 1.4 - t) * 1.2), sl = (f2 - f) / e;
    float light = .5 + .5 * f, sheen = pow(saturate(1 - abs(sl) * .10), 4) * step(0, f);
    float3 c = lerp(A.rgb, B.rgb, .5 + .5 * sin(w * 1.8 + p.x)); c = lerp(c, C.rgb, smoothstep(.6, 1, sin(w * 1.1 - p.x * .8) ) * .5);
    float3 col = Base.rgb * .7 + c * light * light * .44 + lerp(c, 1, .4) * sheen * light * .24;
    return Out(col);
}

// ------------------------------------------------------------------ others

float4 PS_Embers(V i) : SV_Target
{
    float2 p = P(i), m = p; float up = 1 - i.uv.y, t = Time;
    float2 hz = p + (float2(n2(float2(p.x * 7, p.y * 9 + t * .9)), n2(float2(p.x * 7 + 9, p.y * 9 + t * .8))) - .5) * .05;
    float heat = fbm(float2(hz.x * 2.0, hz.y * 2.6 + t * .16) + fbm(hz * 2.4 + t * .08, 4) * 1.3, 5);
    float3 col = Base.rgb * .8 + lerp(B.rgb, A.rgb, heat) * pow(saturate(heat * 1.25 - up * .85), 2) * 1.0;
    col += A.rgb * .10 * exp(-up * 3.2);
    [loop] for (int k = 0; k < 7; k++)
    {
        float s = (4.2 + k * 1.9) * Zoom; float2 q = p - Pull(m, .55) * (1 / (1 + k * .4)); q.x += sin(q.y * 4 + t * .5 + k * 2) * .03;
        q = q * s + float2(k * 5.1, t * (.42 + .07 * k)); float2 id = floor(q), f = q - id; float2 o = h2(id + k * 13);
        float2 c = .2 + .6 * o + .10 * float2(sin(t * 1.7 + o.x * 40), cos(t * 1.3 + o.y * 40)); float d = length((f - c) * float2(1, .82));
        float fl = .55 + .45 * sin(t * (2 + o.x * 5) + o.y * 60), live = step(.55, o.x) * smoothstep(1.05, .15, up);
        col += (lerp(C.rgb, 1, .45) * smoothstep(.045, .008, d) * 1.1 + A.rgb * exp(-d * 17) * .34) * fl * live;
    }
    return Out(col);
}

float4 PS_Grid(V i) : SV_Target
{
    float2 p = Centered(i), m = P(i); p.x -= (Mouse.x - Res.x / Res.y * .5) * .05 * B.w; float hor = .02; float3 col;
    if (p.y < hor)
    {
        float y = hor - p.y; col = lerp(lerp(Base.rgb, B.rgb, .26), Base.rgb * .7, saturate(y * 2.4));
        float2 s = p - float2(0, hor - .16); float d = length(s), cut = smoothstep(.0, .02, frac(s.y * 26 - Time * .25) - saturate((s.y + .02) * 3.0));
        float3 sun = lerp(C.rgb, A.rgb, saturate(s.y * 3 + .5)); col = lerp(col, sun * .95, smoothstep(.212, .206, d) * (s.y < -.02 ? 1 : cut)); col += A.rgb * exp(-max(d - .2, 0) * 7) * .20;
        float r = ridge(abs(p.x) * 1.3 + 2, 6) * .22 * smoothstep(.12, .9, abs(p.x)); col = lerp(col, Base.rgb * .45 + B.rgb * .05, smoothstep(.003, 0, y - r)); col += B.rgb * exp(-abs(y - r) * 260) * .5 * smoothstep(.15, .3, abs(p.x));
    }
    else
    {
        float y = p.y - hor, z = .16 / (y + .004); float2 g = float2(p.x * z * 5.2 * Zoom, z * 3.2 * Zoom + Time * .55); float2 f = abs(frac(g) - .5), w = fwidth(g);
        float2 l = smoothstep(.5 - w * 1.5, .5, f), gl = pow(saturate(f * 2), 14); float fade = smoothstep(.0, .22, y);
        col = Base.rgb * .55 + B.rgb * .10 * exp(-y * 7) + lerp(B.rgb, A.rgb, saturate(y * 2.6)) * (max(l.x, l.y) * .85 + max(gl.x, gl.y) * .26) * fade;
        col += A.rgb * exp(-y * 34) * .45 + C.rgb * exp(-abs(p.x) * 6) * exp(-y * 5) * .18;
    }
    return Out(col);
}

float4 PS_Contours(V i) : SV_Target
{
    float2 p = P(i) * 1.25 * Zoom, m = P(i); float t = Time * .025; float2 d = m - Mouse;
    float h = fbm(p + float2(t, -t * .6) + fbm(p * 1.4 - t, 3) * .7, 5) + exp(-dot(d, d) * 16) * .12 * B.w + dot(Rings(m), 1) * .010;
    float n = h * 26, w = fwidth(n), f = abs(frac(n) - .5), line_ = smoothstep(.5 - w * 1.4, .5, f), major = step(frac((floor(n + .5)) / 5), .01);
    float3 c = lerp(B.rgb, A.rgb, smoothstep(.3, .72, h));
    float3 col = Base.rgb * .85 + c * smoothstep(.35, .95, h) * .22 + c * line_ * lerp(.36, .85, major) + C.rgb * line_ * major * smoothstep(.6, .8, h) * .5;
    return Out(col);
}

float4 PS_Rain(V i) : SV_Target
{
    float2 p = P(i), m = p; float t = Time;
    // drops running down glass, each bending the lights behind it
    float2 n = 0; float wet = 0;
    [loop] for (int k = 0; k < 3; k++)
    {
        float s = (5 + k * 3.5) * Zoom; float2 q = p * float2(s, s * .42) + k * 3.7; float col_ = floor(q.x); q.y -= t * (.16 + .05 * k) * (.6 + h1(float2(col_, k)) * .9) + h1(float2(col_, 9 + k)) * 9;
        float2 id = float2(col_, floor(q.y)), f = frac(q); float2 o = h2(id + k * 19); float x = .3 + .4 * o.x + sin(f.y * 9 + o.y * 6) * .05;
        float y = .5 + .32 * sin(t * .7 * (1 + o.y) + o.x * 6.28); float2 dd = (f - float2(x, y)) * float2(1, 2.4); float r = length(dd), on = step(.35, o.y);
        float dr = smoothstep(.13, .03, r) * on, tr = smoothstep(.05, .0, abs(f.x - x)) * smoothstep(y, y - .4, f.y) * smoothstep(0, .2, f.y) * on * .35; n += dd * dr * 2.4; wet += dr + tr;
    }
    float2 sd = floor(p * 34 * Zoom), so = h2(sd); float sl = length(frac(p * 34 * Zoom) - .3 - .4 * so); float sm = smoothstep(.06 + .12 * so.x, .02, sl) * step(.4, so.y) * (.5 + .5 * sin(t * .3 + so.x * 30)); n += (frac(p * 34 * Zoom) - .3 - .4 * so) * sm * .8;
    float2 q2 = p + n * .55 + Pull(m, .15) + Rings(m) * .03; float3 col = Base.rgb * lerp(1.35, .6, i.uv.y);
    [loop] for (int j = 0; j < 16; j++)
    {
        float2 o = h2(float2(j, 3.3)), o2 = h2(float2(j, 8.1)); float2 c = float2(o.x * Res.x / Res.y + .06 * sin(t * .10 + j), .28 + .62 * o.y); float r = .035 + .085 * o2.x, d = length(q2 - c);
        float3 cc = o2.y < .4 ? A.rgb : o2.y < .75 ? B.rgb : C.rgb; col += cc * (smoothstep(r, r * .82, d) * .20 + smoothstep(r * 1.02, r * .92, d) * smoothstep(r * .78, r * .95, d) * .12 + exp(-d * d / (r * r) * .5) * .09) * (.75 + .25 * sin(t * .4 + j * 2));
    }
    col += A.rgb * wet * .035 + lerp(A.rgb, 1, .5) * saturate(-n.y - n.x) * .22;
    return Out(col);
}

float4 PS_Still(V i) : SV_Target
{
    float2 u = i.uv; float3 col = Base.rgb;
    float g1 = saturate(1 - length((u - float2(.82, .02)) / float2(.55, .70))), g2 = saturate(1 - length((u - float2(.06, .28)) / float2(.40, .55))), g3 = saturate(1 - length((u - float2(.95, 1.05)) / float2(.40, .45)));
    col = lerp(col, B.rgb, g1 * g1 * .42 * A.w); col = lerp(col, A.rgb, g2 * g2 * .11 * A.w); col = lerp(col, A.rgb, g3 * g3 * .13 * A.w);
    return float4(col, 1);
}

// Your own picture, GIF or video. Extra: slow drift (0-1).
float4 PS_Media(V i) : SV_Target
{
    uint w, h; Media.GetDimensions(w, h); float2 s = float2(Res.x / Res.y, 1) / float2((float)w / h, 1); s /= max(s.x, s.y);
    float z = 1 - Extra * (.05 + .03 * sin(Time * .11)); float2 o = Extra * float2(sin(Time * .07), cos(Time * .05)) * .02 + (Mouse / float2(Res.x / Res.y, 1) - .5) * .02 * B.w;
    float2 uv = (i.uv - .5) * s * z / max(Zoom, 1) + .5 + o + Rings(P(i)) * .004;
    return Out(Media.SampleLevel(Lin, uv, 0).rgb);
}

// ------------------------------------------------------------------ the finished window

cbuffer Compose : register(b1)
{
    float2 Win; float Frost; float Stars;       // window size, how frosted panels are, star brightness
    float4 Area;                                // the part that changes when you switch pages (pixels)
    float Fade; float Slide; float Open; float Now; // Fade 0-1: old page to new; Slide: pixels; Open 0-1: window appearing
    float4 Tint;                                // window base color
    float4 Title;                               // where the page title is: it gets a soft shade so it stays readable
};
Texture2D Back : register(t1); Texture2D Page : register(t2); Texture2D Old : register(t3);

float3 StarField(float2 px, float amount)
{
    float3 c = 0;
    [loop] for (int k = 0; k < 2; k++)
    {
        float s = 46 + k * 41; float2 q = px / s + k * 13.7, id = floor(q), f = (q - id) * s; float2 o = h2(id + k * 71), at = (.12 + .76 * o) * s; float d = length(f - at);
        float b = step(.42 + k * .1, h1(id + 5)), tw = .6 + .4 * sin(Now * (.6 + o.x * 2) + o.y * 40), r = .7 + o.x * o.x * 1.1;
        c += b * tw * (smoothstep(r + .8, r - .4, d) * .8 + exp(-d * 1.1) * .16 * o.x) * lerp(float3(.75, .85, 1), float3(1, .92, .82), o.y);
    }
    return c * amount;
}

float4 PS_Compose(V i) : SV_Target
{
    float2 px = i.pos.xy; int3 at = int3(px, 0); float4 ui = Page.Load(at);
    if (Fade < 1 && all(px >= Area.xy) && all(px < Area.zw))
    {
        float e = 1 - pow(1 - Fade, 3); float2 sh = float2(0, Slide);
        float4 a = Page.SampleLevel(Lin, (px - sh * (1 - e)) / Win, 0), b = Old.SampleLevel(Lin, px / Win, 0);
        float from = px.y - Slide * (1 - e);
        if (from < Area.y || from >= Area.w) a = 0;
        // a plain fade keeps what's the same on both rock steady; a page change lets the old one leave first
        ui = Slide == 0 ? lerp(b, a, e) : a * smoothstep(.05, .9, Fade) + b * (1 - smoothstep(0, .5, Fade)) * (1 - smoothstep(.05, .9, Fade));
    }
    float fr = smoothstep(.22, .62, ui.a); float3 bg = Back.SampleLevel(Lin, i.uv, 0).rgb;
    if (fr > 0 && Frost > 0)
    {
        float2 r = 16 / Win * float2(1, 1); float3 s = 0;
        [unroll] for (int k = 0; k < 8; k++) { float2 o; sincos(k * .785 + .3, o.x, o.y); s += Back.SampleLevel(Lin, i.uv + o * r * (k & 1 ? 2.1 : 1), 3).rgb; }
        bg = lerp(bg, s / 8, fr * Frost);
    }
    if (Stars > 0) bg += StarField(px, Stars) * (1 - fr) * smoothstep(.95, .25, dot(bg, .5));
    float lum = dot(bg, float3(.30, .59, .11)), knee = .20 + .55 * Tint.w * Tint.w; // very bright spots are held back
    if (lum > knee) bg *= (knee + (lum - knee) * .4) / lum;
    float2 tq = saturate((px - Title.xy) / max(Title.zw, 1)); float shade = (1 - smoothstep(.45, 1, tq.x)) * (1 - smoothstep(.5, 1, tq.y)) * step(Title.x, px.x) * smoothstep(-80, 10, px.y - Title.y);
    bg = lerp(bg, Tint.rgb * .6, shade * .55 * smoothstep(.08, .30, lum));
    float2 v = i.uv - .5; bg *= 1 - dot(v, v) * .35;
    ui *= lerp(.0, 1, smoothstep(0, .8, Open));
    float3 c = bg * (1 - ui.a) + ui.rgb;
    c = lerp(Tint.rgb, c, smoothstep(0, .6, Open));
    c += (h1(px + frac(Now) * 91) + h1(px + 37) - 1) / 255;   // hides the steps in dark gradients
    return float4(c, 1);
}


// ---- clips: the screen as brightness and color the way video stores it (BT.709), and as it is
float4 PS_Luma(V i) : SV_Target { return dot(Media.Sample(Lin, i.uv).rgb, float3(.18259, .61423, .06201)) + 16 / 255.; }
float4 PS_Chroma(V i) : SV_Target { float3 c = Media.Sample(Lin, i.uv).rgb; return float4(dot(c, float3(-.10064, -.33857, .43922)), dot(c, float3(.43922, -.39894, -.04027)), 0, 0) + 128 / 255.; }
float4 PS_Plain(V i) : SV_Target { return float4(Media.Sample(Lin, i.uv).rgb, 1); }
