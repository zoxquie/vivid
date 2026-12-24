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

// ------------------------------------------------------------------ clean ones

// a few quiet stars; the backgrounds below only put them where there's sky
float Sky(float2 p)
{
    float c = 0, u = min(1, Res.y / 640); // smaller and fainter in small pictures
    [loop] for (int k = 0; k < 2; k++) { float s = 15 + k * 11; float2 q = p * s + k * 13.7, id = floor(q), o = h2(id + k * 71); float d = length(q - id - .12 - .76 * o) / s * Res.y, r = (.7 + o.x * o.x) * u; c += u * u * step(.62, h1(id + 5)) * (.6 + .4 * sin(Time * (.5 + o.x) + o.y * 40)) * (smoothstep(r + .9, r - .4, d) * .75 + exp(-d) * .12); }
    return c;
}
// soft colors flowing into each other, nothing else
float3 Mesh(float2 p, float t, float tight)
{
    float ax = Res.x / Res.y; float4 w; float2 d;
    d = p - float2(ax * (.20 + .12 * sin(t * .9)), .25 + .16 * cos(t * .7)); w.x = exp(-dot(d, d) * tight);
    d = p - float2(ax * (.80 + .10 * cos(t * .8 + 1)), .30 + .20 * sin(t * .6 + 2)); w.y = exp(-dot(d, d) * tight);
    d = p - float2(ax * (.55 + .20 * sin(t * .5 + 4)), .95 + .12 * cos(t * .9 + 1)); w.z = exp(-dot(d, d) * tight);
    d = p - float2(ax * (.45 + .25 * cos(t * .4)), .52 + .18 * sin(t * .75 + 5)); w.w = exp(-dot(d, d) * tight * 1.3) * 1.25 + .10;
    return (A.rgb * w.x + B.rgb * w.y + C.rgb * w.z * .85 + Base.rgb * .35 * w.w) / (w.x + w.y + w.z + w.w);
}
float4 PS_Mesh(V i) : SV_Target
{
    float2 m = P(i), p = m + Pull(m, .30) + Rings(m) * .03; float t = Time * .16;
    p += .10 * float2(sin(p.y * 3.1 * Zoom + t), cos(p.x * 2.7 * Zoom - t * .8));
    float3 c = Mesh(p, t, 5.2); float l = dot(c, float3(.3, .59, .11)); c = max(0, l + (c - l) * 1.35);
    return Out(Base.rgb * .2 + c * .74);
}

// the same colors behind ribbed glass
float4 PS_Glass(V i) : SV_Target
{
    float2 m = P(i), p = m; float t = Time * .20, n = 17 * Zoom, x = p.x * n, f = frac(x) - .5;
    p.x = (floor(x) + .5) / n - f * 5.5 / n; p += Pull(p, .35) + Rings(m) * .03;     // each rib shows a wider piece, mirrored
    p = mul(rot(.35), p - .5) + .5; float3 c = Mesh(p, t, 9); float l = dot(c, float3(.3, .59, .11)); c = max(0, l + (c - l) * 1.4);
    float blob = smoothstep(.42, .10, length(p - float2(Res.x / Res.y * (.5 + .22 * sin(t * .6)), .5 + .2 * cos(t * .5)))); c = lerp(c, lerp(C.rgb, 1, .15), blob * .75);
    float edge = pow(abs(f) * 2, 5), lit = smoothstep(-.5, .5, f);
    return Out(c * (.40 + .28 * lit) + Base.rgb * .2 + lerp(A.rgb, 1, .6) * pow(saturate(1 - abs(f + .36) * 11), 2) * .10 - edge * .05);
}

float4 PS_Dunes(V i) : SV_Target
{
    float2 m = P(i), p = m; float up = 1 - i.uv.y, ax = Res.x / Res.y; p.x += (Mouse.x - ax * .5) * .03 * B.w; float2 sun = float2(ax * .70, .66);
    float d = length(float2(p.x, up) - sun); float3 col = lerp(lerp(B.rgb, A.rgb, .35) * .46, Base.rgb * .9 + B.rgb * .10, smoothstep(.30, 1.05, up));
    col += lerp(C.rgb, 1, .25) * (smoothstep(.088, .084, d) * .62 + exp(-d * 4.6) * .30);
    [loop] for (int k = 0; k < 6; k++)
    {
        float z = k / 5.0, s = lerp(2.3, .85, z) * Zoom, x = p.x * s + k * 7.31 + Time * (.004 + .010 * z);
        float e = .02, h0 = n2(float2(x, k)) * .7 + n2(float2(x * 2.1 + 3, k + 9)) * .3, h1_ = n2(float2(x + e, k)) * .7 + n2(float2((x + e) * 2.1 + 3, k + 9)) * .3;
        float h = lerp(.50, -.03, z) + (h0 - .5) * lerp(.16, .34, z), slope = (h1_ - h0) / e;
        float3 far = lerp(B.rgb, A.rgb, .45) * .42, near_ = Base.rgb * .45 + B.rgb * .05, c = lerp(far, near_, pow(z, .7));
        float depth = h - up; c += lerp(A.rgb, C.rgb, .5) * smoothstep(-.4, 1.1, -slope) * (1 - z * .72) * .24 * exp(-max(depth, 0) * 20); c += far * (1 - z) * .25 * smoothstep(.0, .22, depth);
        col = lerp(col, c, smoothstep(-.0015, .0015, depth));
    }
    return Out(col + dot(Rings(m), 1) * .02 * A.rgb);
}

float4 PS_Horizon(V i) : SV_Target
{
    float2 m = P(i), p = m; float ax = Res.x / Res.y, R = 1.75 / Zoom; p += Rings(m) * .008; float2 c = float2(ax * .5 + (Mouse.x - ax * .5) * -.03 * B.w, .74 + R);
    float2 q = p - c; float d = length(q) - R, a = atan2(q.x, -q.y), t = Time * .05; float at = .22 * sin(t), g = exp(-pow((a - at) * 2.6, 2)), wide = exp(-pow((a - at) * 1.25, 2));
    float3 col = Base.rgb * .32;
    if (d > 0)
    {
        col += lerp(A.rgb, 1, .55) * exp(-d * 190) * (.18 + 1.0 * g) + A.rgb * exp(-d * 34) * (.10 + .75 * g) + B.rgb * exp(-d * 9) * (.07 + .42 * wide) + C.rgb * exp(-d * 3.6) * .13 * wide + Sky(m) * .55 * smoothstep(.02, .30, d);
    }
    else
    {
        float n = fbm(float2(a * 9 + t * .4, d * 14 + 4), 5); col = Base.rgb * .20 + A.rgb * exp(d * 26) * (.05 + .34 * g) * (.6 + .8 * n) + B.rgb * exp(d * 7) * .10 * wide * n;
        col += lerp(A.rgb, 1, .6) * exp(d * 240) * (.10 + .9 * g);
    }
    return Out(col);
}

float4 PS_Halo(V i) : SV_Target
{
    float2 m = P(i), p = Centered(i) + Pull(m, .10) + Rings(m) * .012; float t = Time * .16, l = length(p), a = atan2(p.y, p.x), R = .33 / Zoom, d = l - R;
    float br = .30 + .70 * pow(.5 + .5 * cos(a - t), 2) + .45 * pow(.5 + .5 * cos(a + t * .6 + 2.4), 4); float3 c = lerp(A.rgb, B.rgb, .5 + .5 * sin(a + t * .7)); c = lerp(c, C.rgb, smoothstep(.2, 1, sin(a - t * .5 + 2)) * .85);
    float3 col = Base.rgb * lerp(.30, .55, smoothstep(R * .6, R * 2.4, l));
    if (d > 0) col += c * br * (exp(-d * 26) * .55 + exp(-d * 7) * .30 + exp(-d * 2.6) * .10); else col += c * br * (exp(d * 60) * .45 + exp(d * 15) * .10);
    return Out(col + lerp(c, 1, .60) * smoothstep(.0055, .0010, abs(d)) * (.25 + .85 * br));
}

float4 PS_Bokeh(V i) : SV_Target
{
    float2 m = P(i), p = m; float t = Time; float3 col = Base.rgb * .62 + B.rgb * .13 * smoothstep(1.1, 0, length(p - float2(Res.x / Res.y * .8, .1))) + A.rgb * .10 * smoothstep(1.0, 0, length(p - float2(Res.x / Res.y * .15, .95)));
    [loop] for (int k = 0; k < 5; k++)
    {
        float s = (1.7 + k * .95) * Zoom; float2 q = p + Pull(m, .22) / (1 + k * .5) + Rings(m) * .01; q = mul(rot(k * .9), q) * s + float2(k * 9.3, k * 4.1) + t * float2(.010, .016) * (k % 2 ? 1 : -1);
        float2 id = floor(q), f = q - id, o = h2(id + k * 23), o2 = h2(id + k * 41 + 7); float r = .10 + .17 * o2.x; float2 c = r + .02 + (1 - 2 * r - .04) * o; float d = length(f - c), soft = lerp(.10, .012, k / 4.0);
        float on = step(.38, o2.y) * (.45 + .55 * sin(t * (.18 + .25 * o.x) + o.y * 40)); float3 cc = o.x < .45 ? A.rgb : o.x < .78 ? B.rgb : C.rgb;
        col += cc * max(on, 0) * (smoothstep(r + soft * .5, r - soft, d) * .17 + smoothstep(r + .012, r - .006, d) * smoothstep(r - .07, r, d) * .13 * (k / 4.0));
    }
    return Out(col);
}

float4 PS_Waves(V i) : SV_Target
{
    float2 m = P(i), p = m; p.y += Rings(m).y * .012; float t = Time * .20; float3 col = lerp(A.rgb, C.rgb, .25) * lerp(.40, .52, i.uv.x) + Base.rgb * .2;
    [loop] for (int k = 0; k < 8; k++)
    {
        float z = k / 7.0, x = p.x * (1.15 + .25 * sin(k * 2.3)) * Zoom; float y = .10 + .118 * k + .060 * sin(x * 2.0 + t * (.6 + .12 * k) + k * 1.9) + .030 * sin(x * 3.7 - t * .7 + k * 3.1) + (Mouse.y - .5) * .03 * B.w * z;
        float d = p.y - y; float3 c = lerp(lerp(A.rgb, B.rgb, smoothstep(0, .65, z)) * .44, Base.rgb * .55, smoothstep(.25, 1, z)) + lerp(A.rgb, C.rgb, z) * .05 * (1 - z);
        col *= 1 - .42 * exp(-max(-d, 0) * 26) * step(d, 0);                          // each sheet throws a soft shadow on the one behind it
        c += lerp(A.rgb, 1, .3) * exp(-max(d, 0) * 38) * .055 * (1 - z * .6); col = lerp(col, c, smoothstep(-.0012, .0012, d));
    }
    return Out(col);
}

float4 PS_Dots(V i) : SV_Target
{
    float2 m = P(i), p = m; float t = Time * .45, n = 34 * Zoom; float2 g = p * n, id = floor(g) + .5, f = g - id, c = id / n, d = c - Mouse;
    float w = .5 + .5 * sin(c.x * 4.2 + sin(c.y * 3.1 + t * .7) * 1.4 - t), w2 = .5 + .5 * sin(c.y * 5.0 - c.x * 2.2 + t * .8 + 2); float v = w * w2 + exp(-dot(d, d) * 26) * .65 * B.w + dot(Rings(c), Rings(c)) * .35; v = saturate(v);
    float r = .055 + .20 * v, aa = n / Res.y * .8; float3 cc = lerp(B.rgb, A.rgb, saturate(v * 1.4)); cc = lerp(cc, C.rgb, smoothstep(.65, 1, v) * .7);
    float3 col = Base.rgb * .75 + lerp(B.rgb, A.rgb, w) * .07 * w2; col += cc * smoothstep(r + aa, r - aa, length(f)) * (.13 + .85 * v);
    return Out(col);
}

// one petal around the origin, tip up, from -1 to 1
float petal(float2 p, float soft)
{
    float y = saturate(p.y * .5 + .5), w = .74 * pow(y, .62) * sqrt(saturate(1 - pow(y, 3.2)));       // narrow at the stem, round at the top
    float notch = smoothstep(-soft, soft + .03, length(float2(p.x * 1.9, p.y - 1.06)) - .30); return smoothstep(soft, -soft, abs(p.x) - w) * notch * step(abs(p.y), 1.0);
}
float4 PS_Blossom(V i) : SV_Target
{
    float2 m = P(i), p = m; float t = Time, ax = Res.x / Res.y; float2 g1 = p - float2(ax * .80, .08), g2 = p - float2(ax * .08, .95);
    float3 col = Base.rgb * lerp(.95, .5, i.uv.y) + lerp(A.rgb, C.rgb, .3) * .34 * exp(-dot(g1, g1) * 1.7) + B.rgb * .20 * exp(-dot(g2, g2) * 1.8);
    [loop] for (int b = 0; b < 3; b++) { float s0 = 2.0 + b; float2 q0 = p * s0 + float2(t * .02, -t * .03) + b * 5.3, id0 = floor(q0), f0 = q0 - id0, o0 = h2(id0 + b * 17); float r0 = .16 + .14 * o0.x; col += lerp(A.rgb, C.rgb, o0.y) * smoothstep(r0, r0 - .14, length(f0 - .32 - .36 * o0)) * .055 * step(.4, o0.y); }
    [loop] for (int k = 0; k < 6; k++)
    {
        float z = k / 5.0, s = lerp(6.4, 2.1, z) * Zoom, soft = k == 5 ? .30 : k == 4 ? .10 : .05; float2 q = p + Pull(m, .45) * (.3 + z); q = q * s + float2(-t * (.08 + .04 * k), -t * (.13 + .05 * k)) + k * 6.7; q.x += sin(q.y * .8 + t * .3 + k) * .25;
        float2 id = floor(q), f = q - id, o = h2(id + k * 29), o2 = h2(id + k * 53 + 3); float2 c = .30 + .40 * o; float a = o2.x * 6.28 + t * (.18 + .4 * o.y) * (o2.x < .5 ? 1 : -1), size = .13 + .07 * o.y;
        float2 l = mul(rot(a), f - c) / size; float turn = .42 + .58 * abs(cos(t * (.3 + .3 * o.x) + o.y * 20)); l.x /= turn; float a_ = petal(l, soft) * step(.62, o2.y);
        float3 cc = lerp(lerp(A.rgb, 1, .22), lerp(C.rgb, 1, .40), saturate(l.y * .5 + .5)) * (.66 + .34 * turn) * (1 - .06 * smoothstep(.10, 0, abs(l.x)) * step(l.y, .5)); col = lerp(col, cc * lerp(.60, .98, z), a_ * (k == 5 ? .28 : lerp(.40, .90, z)));
    }
    return Out(col);
}

float4 PS_City(V i) : SV_Target
{
    float2 m = P(i), p = m; float up = 1 - i.uv.y, ax = Res.x / Res.y, t = Time; float2 moon = float2(ax * .76, .80); float dm = length(float2(p.x, up) - moon);
    float3 col = lerp(lerp(B.rgb, A.rgb, .4) * .36, Base.rgb * .75, smoothstep(.10, .85, up)) + lerp(C.rgb, 1, .5) * (smoothstep(.052, .049, dm) * .70 + exp(-dm * 6.5) * .16) + Sky(m) * .45 * smoothstep(.45, .85, up) * step(.07, dm);
    [loop] for (int k = 0; k < 5; k++)
    {
        float z = k / 4.0, s = lerp(17, 6.5, z) * Zoom, x = p.x * s + k * 37 + (Mouse.x - ax * .5) * .22 * z * B.w + t * .012 * (1 - z); float id = floor(x), f = x - id; float2 o = h2(float2(id, k * 7 + 1)), o2 = h2(float2(id + 40, k * 3));
        float h = lerp(.46, .10, z) + (o.x * o.x) * lerp(.22, .30, z), top = h; float inset = .05 + .16 * o2.x; top -= (f < inset || f > 1 - inset * .8) ? .03 + .05 * o2.y : 0;   // stepped roofs
        float mast = step(.80, o.y) * step(abs(f - .5), .016 * s / 9) * step(up, h + .05); float in_ = max(step(up, top), mast); float3 body = lerp(lerp(B.rgb, A.rgb, .4) * .24 + Base.rgb * .3, Base.rgb * .30, pow(z, .6));
        body += lerp(B.rgb, A.rgb, .4) * .16 * (1 - z) * smoothstep(.35, 0, up);                             // haze gathers at the bottom
        float wn = lerp(5, 9, z); float2 g = float2(f * wn, up * s * wn * .62), gi = floor(g), gf = g - gi; float2 r = h2(gi + float2(id * 13.1, k * 91)); float lit = step(.70, r.x) * smoothstep(.0, .12, sin(t * .05 * (1 + r.y) + r.y * 60) + .75);
        float wmask = step(.24, gf.x) * step(gf.x, .78) * step(.30, gf.y) * step(gf.y, .76) * step(up, top - .012) * step(.07, f) * step(f, .93); float3 wc = lerp(lerp(C.rgb, 1, .35), lerp(A.rgb, 1, .3), step(.72, r.y));
        col = lerp(col, body + wc * lit * wmask * lerp(.16, .62, z), in_);
    }
    return Out(col + dot(Rings(m), 1) * .015 * A.rgb);
}

float4 PS_Orbits(V i) : SV_Target
{
    float2 m = P(i), p = Centered(i); p -= (Mouse - float2(Res.x / Res.y, 1) * .5) * .03 * B.w; p += Rings(m) * .01; float px = 1.2 / Res.y; float3 col = Base.rgb * .62 + B.rgb * .10 * exp(-dot(p, p) * 3);
    p = mul(rot(-.28), p); p.y *= 2.3; p *= Zoom; float l = length(p * float2(1, .75)), a = atan2(p.y, p.x), t = Time * .22; float L = length(p), aa = length(float2(ddx(L), ddy(L)));
    col += lerp(C.rgb, 1, .6) * smoothstep(.040, .034, length(p * float2(1, 1 / 2.3))) + C.rgb * exp(-length(p * float2(1, 1 / 2.3)) * 13) * .50;
    [loop] for (int k = 0; k < 8; k++)
    {
        float r = .13 + .105 * k + .012 * k * k, at = t / (.35 + r * 1.5) * 1.1 + k * 2.4, d = abs(L - r); float3 c = lerp(A.rgb, B.rgb, frac(k * .39)); if (k == 3 || k == 6) c = C.rgb;
        float behind = frac((at - a) / 6.28318); float trail = pow(1 - behind, 5); float ln = smoothstep(aa * 1.5, aa * .3, d); col += lerp(c, 1, .2) * ln * (.10 + .75 * trail);
        float2 b = r * float2(cos(at), sin(at)); float2 e = (p - b) * float2(1, 1 / 2.3); float dd = length(e), rad = .007 + .006 * h1(float2(k, 4)); col += lerp(c, 1, .45) * smoothstep(rad + px * 1.5, rad - px, dd) + c * exp(-dd * 52) * .45;
    }
    return Out(col);
}

float4 PS_Beams(V i) : SV_Target
{
    float2 m = P(i), p = m + Rings(m) * .01; float ax = Res.x / Res.y, t = Time * .10; float2 o = p - float2(ax * .24, -.42); float a = atan2(o.x, o.y), l = length(o); a += (Mouse.x - ax * .5) * -.04 * B.w;
    float n = n2(float2(a * 7 * Zoom + t, t * .6)) * .55 + n2(float2(a * 17 * Zoom - t * 1.3, t + 5)) * .30 + n2(float2(a * 39 * Zoom + t, 9)) * .15, r = pow(saturate(n * 1.55 - .42), 1.7);
    float fall = exp(-(l - .42) * 1.25) * smoothstep(1.25, .1, abs(a - .42)); float3 c = lerp(A.rgb, B.rgb, saturate(l * .9 - .35)); float3 col = Base.rgb * lerp(.85, .42, i.uv.y) + c * r * fall * 1.05 + lerp(C.rgb, A.rgb, .4) * fall * fall * .22;
    [loop] for (int k = 0; k < 4; k++)
    {
        float s = (5 + k * 3) * Zoom; float2 q = (p + Pull(m, .3)) * s + float2(Time * .05 * (k % 2 ? 1 : -1), Time * (.035 + .012 * k)) + k * 11; float2 id = floor(q), f = q - id, h = h2(id + k * 17); float d = length(f - .15 - .7 * h);
        col += lerp(C.rgb, 1, .6) * smoothstep(.030 + .02 * h.x, .0, d) * (.10 + r * fall * 1.5) * (.55 + .45 * sin(Time * (.4 + h.x) + h.y * 40)) * step(.35, h.y);
    }
    return Out(col);
}

// ------------------------------------------------------------------ more worlds

float4 PS_Hole(V i) : SV_Target
{
    float2 m = P(i), p = Centered(i) + Pull(m, .06) + Rings(m) * .01; p = mul(rot(-.22), p) * Zoom; float t = Time * .22, l = length(p), R = .135;
    float2 bent = p * (1 + .030 / max(l * l, .012)); float3 col = Base.rgb * .35 + Sky(bent + 1.7) * .5 * smoothstep(R * 1.3, R * 2.4, l) + B.rgb * .06 * exp(-l * 3);
    float2 q = float2(p.x, p.y * 5.2); float e = length(q), a = atan2(q.y, q.x), side = .55 + .45 * cos(atan2(p.y, p.x) - 3.14159);   // the side coming at you is brighter
    float n = fbm(float2(cos(a + t * 1.6 / (e + .25)), sin(a + t * 1.6 / (e + .25))) * (2.5 + e * 9) + e * 7, 4), band = smoothstep(.17, .24, e) * exp(-max(e - .24, 0) * 5.5) * (.35 + 1.1 * n);
    float3 hot = lerp(lerp(C.rgb, 1, .45), A.rgb, smoothstep(.2, .5, e)); hot = lerp(hot, B.rgb, smoothstep(.45, .95, e)); float front = p.y > 0 || l > R * 1.02 ? 1 : 0;
    float n2_ = fbm(float2(cos(atan2(p.y, p.x) - t), sin(atan2(p.y, p.x) - t)) * 3 + l * 18, 3), arc = smoothstep(R * 1.02, R * 1.20, l) * exp(-max(l - R * 1.2, 0) * 24) * (.45 + .9 * n2_) * (p.y < 0 ? 1 : .55);
    col = lerp(col, Base.rgb * .05, smoothstep(R * 1.04, R * .99, l)); col += lerp(lerp(C.rgb, 1, .4), A.rgb, smoothstep(R, R * 2, l)) * arc * (.35 + side) * .75; col += lerp(C.rgb, 1, .7) * smoothstep(.0045, .0, abs(l - R * 1.05)) * (.4 + .6 * side);
    col += hot * band * front * (.30 + side) * 1.05; return Out(col);
}

float4 PS_Meteors(V i) : SV_Target
{
    float2 m = P(i), p = m; float up = 1 - i.uv.y, ax = Res.x / Res.y; float3 col = lerp(lerp(B.rgb, A.rgb, .35) * .34, Base.rgb * .55, smoothstep(.05, .80, up)) + Sky(p) * .70 * smoothstep(.12, .5, up);
    float band = exp(-pow((up - .72 + (p.x - ax * .5) * .42) * 4.2, 2)); col += lerp(B.rgb, A.rgb, .5) * band * fbm(p * 3.2 + 4, 5) * .20;
    [loop] for (int k = 0; k < 6; k++)
    {
        float T = 3.2 + k * 1.37, n = Time / T + k * .37, id = floor(n), f = n - id; float2 o = h2(float2(id, k * 9 + 2)), o2 = h2(float2(id + 7, k * 5)); if (o2.y < .25) continue;
        float2 dir = normalize(float2(-1, .42 + .22 * o2.x)), from = float2(ax * (.25 + 1.0 * o.x), -.05 + .35 * o.y), head = from + dir * f * 2.1; float2 d = p - head; float along = dot(d, -dir), sidew = abs(dot(d, float2(-dir.y, dir.x))), len = .20 + .26 * o2.x;
        float live = smoothstep(0, .08, f) * smoothstep(.62, .30, f), tail = saturate(1 - along / len) * step(0, along); col += lerp(A.rgb, 1, .55 + .4 * tail * tail) * (smoothstep(.0028 * (.3 + tail), 0, sidew) * tail * tail * 1.1 + exp(-dot(d, d) * 9000) * 1.0 + exp(-sidew * 90) * tail * tail * .10) * live;
    }
    [loop] for (int r = 0; r < 3; r++) { float h = .17 - r * .06 + peaks(p.x * (1.0 - r * .12) + r * 3, 5.3 + r * 4) * (.17 - r * .03); col = lerp(col, lerp(lerp(B.rgb, A.rgb, .3) * .15, Base.rgb * .22, r / 2.0), smoothstep(.0025, 0, up - h)); }
    return Out(col + dot(Rings(m), 1) * .015 * A.rgb);
}

float4 PS_Clouds(V i) : SV_Target
{
    float2 m = P(i), p = m + Pull(m, .05); float up = 1 - i.uv.y, ax = Res.x / Res.y, t = Time * .018; float2 sun = float2(ax * .68, .60); float ds = length(float2(p.x, up) - sun);
    float3 col = lerp(lerp(C.rgb, A.rgb, .45) * .62, lerp(B.rgb, Base.rgb, .55) * .55, smoothstep(.42, 1.0, up)) + lerp(C.rgb, 1, .35) * (exp(-ds * 5) * .38 + smoothstep(.050, .046, ds) * .55);
    [loop] for (int k = 0; k < 6; k++)
    {
        float z = k / 5.0, s = lerp(3.4, 1.1, z) * Zoom; float2 q = float2(p.x * s + t * (1 + 3.5 * z) + k * 5.7, up * s * 1.7 + k * 3.1); float w = fbm(q + fbm(q * 1.7 + t, 3) * .5, 5), h = lerp(.58, .06, z) + (w - .5) * lerp(.20, .42, z);
        float d = h - up, body = smoothstep(-.004, lerp(.020, .035, z), d), top = exp(-max(d, 0) * lerp(26, 11, z)); float glow = exp(-abs(p.x - sun.x) * 1.7);
        float3 lit = lerp(A.rgb, lerp(C.rgb, 1, .35), .35 + .45 * glow) * lerp(.58, .34, z), low = lerp(lerp(B.rgb, A.rgb, .35) * .36, Base.rgb * .55 + B.rgb * .07, z); col = lerp(col, lerp(low, lit, top * (.45 + .75 * w)), body * .96);
    }
    return Out(col + dot(Rings(m), 1) * .02 * A.rgb);
}

float4 PS_Fireflies(V i) : SV_Target
{
    float2 m = P(i), p = m; float up = 1 - i.uv.y, ax = Res.x / Res.y, t = Time; float moon = exp(-dot(p - float2(ax * .60, .16), p - float2(ax * .60, .16)) * 2.4); float3 fog = lerp(B.rgb, A.rgb, .25), col = Base.rgb * .45 + fog * (.10 + .30 * moon);
    [loop] for (int k = 0; k < 5; k++)
    {
        float z = k / 4.0, s = lerp(11, 2.6, z) * Zoom, x = p.x * s + k * 21.7 + (Mouse.x - ax * .5) * .30 * z * B.w; x += sin(up * 3 + k) * .06; float id = floor(x), f = x - id; float2 o = h2(float2(id, k * 3 + 1)); float c = .3 + .4 * o.x, w = lerp(.055, .13, o.y) * (1 + .55 * exp(-up * 9)) * (1 - .25 * up);
        float bark = n2(float2(x * 9, up * 14 * s * .2)) * .012, trunk = smoothstep(w + .012, w - .004, abs(f - c) + bark) * step(.22, o.y); float3 dark = lerp(fog * .16 + Base.rgb * .30, Base.rgb * .10, z);
        col = lerp(col, dark, trunk); col += fog * lerp(.045, .012, z) * exp(-up * 4.2) * (.5 + fbm(float2(p.x * 2.2 + t * .03 * (k + 1), up * 3 + k), 3));
    }
    float gr = .055 + .03 * n2(float2(p.x * 7, 3)) + .022 * n2(float2(p.x * 46, 8)); col = lerp(col, Base.rgb * .07, smoothstep(.004, 0, up - gr));
    [loop] for (int j = 0; j < 4; j++)
    {
        float s = (3.0 + j * 1.5) * Zoom; float2 q = (p + Pull(m, .35)) * s + j * 8.3, id = floor(q), f = q - id, o = h2(id + j * 19), o2 = h2(id + j * 31 + 5); float2 c = .5 + .22 * float2(sin(t * (.21 + .2 * o.x) + o.y * 40), cos(t * (.17 + .2 * o.y) + o.x * 40));
        float d = length(f - c) / s, edge = pow(saturate(1 - dot(f - c, f - c) / .078), 2), on = pow(saturate(sin(t * (.55 + .7 * o2.x) + o2.y * 40) * .75 + .25), 2) * step(.42, o2.y) * smoothstep(1.0, .55, up); col += (lerp(C.rgb, 1, .55) * exp(-d * d * 90000) + C.rgb * exp(-d * 62) * .46 * edge + C.rgb * exp(-d * 18) * .09 * edge) * on;
    }
    return Out(col);
}

float4 PS_Bubbles(V i) : SV_Target
{
    float2 m = P(i), p = m; float t = Time, up = 1 - i.uv.y; float3 col = lerp(Base.rgb * .45 + B.rgb * .06, lerp(B.rgb, A.rgb, .45) * .42, pow(up, 1.6));
    float a = atan2(p.x - Res.x / Res.y * .38, p.y + .55), ray = n2(float2(a * 11 + t * .05, t * .06)) * .6 + n2(float2(a * 27 - t * .07, 4)) * .4; col += A.rgb * pow(saturate(ray * 1.5 - .5), 2) * .42 * up * up;
    [loop] for (int k = 0; k < 6; k++)
    {
        float s = lerp(9, 1.9, k / 5.0) * Zoom, soft = k == 5 ? .05 : .010; float2 q = p + Pull(m, .5) * (.25 + k * .1) + Rings(m) * .012; q = q * s + float2(k * 7.3, t * (.16 + .035 * k)); q.x += sin(q.y * 1.1 + k * 2 + t * .2) * .16; float2 id = floor(q), f = q - id, o = h2(id + k * 27), o2 = h2(id + k * 43 + 9);
        float r = .06 + .15 * o.x * o.x; float2 c = r + .03 + (1 - 2 * r - .06) * o2, d = (f - c) / r; float l = length(d); if (o.y < .55) continue; float in_ = smoothstep(1 + soft / r, 1 - soft / r, l), rim = pow(saturate(l), 5) * in_, near_ = lerp(.35, 1, k / 5.0) * (k == 5 ? .45 : 1);
        col += (lerp(A.rgb, 1, .35) * rim * .42 + A.rgb * in_ * .035 + lerp(C.rgb, 1, .6) * smoothstep(.26, .05, length(d - float2(-.38, -.42))) * .75 + lerp(C.rgb, 1, .3) * smoothstep(.20, .0, length(d - float2(.42, .46))) * .22) * near_;
    }
    return Out(col);
}

float4 PS_Lava(V i) : SV_Target
{
    float2 m = P(i), p = m + Pull(m, .25) + Rings(m) * .02; float ax = Res.x / Res.y, t = Time * .13, f = 0; float2 g = 0; float3 mix_ = 0;
    [loop] for (int k = 0; k < 11; k++)
    {
        float2 o = h2(float2(k, 3.7)), o2 = h2(float2(k, 9.1)); float2 c = float2(ax * (.06 + .88 * o.x) + .10 * sin(t * (1.1 + o2.x) + k), .5 + .62 * sin(t * (.55 + .8 * o.y) + o2.y * 6.28)); float r = (.070 + .070 * o2.x) / sqrt(Zoom); float2 d = p - c; float v = 1.35 * r * r / (dot(d, d) + .35 * r * r); f += v; g -= d * v * v / (r * r);
        mix_ += lerp(lerp(A.rgb, B.rgb, o.y), C.rgb, step(.72, o2.y) * .8) * v;
    }
    f += .30 * smoothstep(.90, 1.06, p.y) + .30 * smoothstep(.10, -.06, p.y); mix_ /= max(f, .001); float in_ = smoothstep(.98, 1.04, f), edge = exp(-abs(f - 1.02) * 5); float lit = lerp(.5, saturate(.5 + g.y / (length(g) + 9) * .62), exp(-max(f - 1, 0) * 2.6));
    float3 col = Base.rgb * .55 + lerp(B.rgb, A.rgb, i.uv.y) * .10 + mix_ * exp(-max(1 - f, 0) * 3.4) * .20; float3 body = mix_ * (.42 + .30 * lit + .22 * saturate(f - 1)) + lerp(mix_, 1, .5) * edge * lit * .22; return Out(lerp(col, body, in_));
}

float4 PS_Hex(V i) : SV_Target
{
    float2 m = P(i), p = m; float t = Time * .35; const float2 r = float2(1, 1.7320508), h = r * .5; float2 u = p * 11 * Zoom, a = fmod(u + 200 * r, r) - h, b = fmod(u + 200 * r - h, r) - h, g = dot(a, a) < dot(b, b) ? a : b, id = u - g;
    float2 q = abs(g); float e = .5 - max(dot(q, normalize(r)), q.x); float2 c = id / (11 * Zoom), d = c - Mouse; float n = n2(id * .23 + t * .5) * .6 + n2(id * .61 - t * .4 + 9) * .4, v = pow(saturate(n * 1.9 - .62), 2) + exp(-dot(d, d) * 22) * .55 * B.w + saturate(length(Rings(c))) * .6;
    float3 cc = lerp(lerp(B.rgb, A.rgb, saturate(v * 1.2)), C.rgb, smoothstep(.75, 1.3, v) * .6); float px = 11 * Zoom / Res.y, gap = smoothstep(.030 - px, .030 + px, e), rim = gap * smoothstep(.075 + px, .045, e);
    return Out(Base.rgb * .42 + gap * (Base.rgb * .35 + cc * (.030 + .46 * v) * (.70 + .6 * e)) + lerp(cc, 1, .25) * rim * (.07 + .55 * v));
}

float seg(float2 p, float2 a, float2 b) { float2 pa = p - a, ba = b - a; return length(pa - ba * saturate(dot(pa, ba) / dot(ba, ba))); }
float2 knot(float2 id, float t) { float2 o = h2(id); return id + .5 + .36 * float2(sin(t * (.5 + o.x) + o.y * 40), cos(t * (.4 + o.y) + o.x * 40)); }
float4 PS_Links(V i) : SV_Target
{
    float2 m = P(i), p = m; float t = Time * .55; float3 col = Base.rgb * .60 + B.rgb * .11 * exp(-length(p - float2(Res.x / Res.y * .8, .2)) * 1.7) + A.rgb * .07 * exp(-length(p - float2(Res.x / Res.y * .15, .9)) * 1.9);
    [loop] for (int k = 0; k < 2; k++)
    {
        float s = (4.6 + k * 2.9) * Zoom, dim = k == 0 ? 1 : .38; float2 q = p * s + k * 17.3 + Pull(m, .5) * s * .3, id = floor(q); float2 pt[9]; int n = 0; float w = .9 * s / Res.y;
        [unroll] for (int y = -1; y <= 1; y++) [unroll] for (int x = -1; x <= 1; x++) pt[n++] = knot(id + float2(x, y), t); float2 mq = Mouse * s + k * 17.3; float ln = 0, dots = 0, halo = 0;
        [unroll] for (int j = 0; j < 9; j++) { float len = length(pt[4] - pt[j]); if (j != 4) ln += smoothstep(w * 1.7, w * .3, seg(q, pt[4], pt[j])) * smoothstep(1.35, .55, len); float d = length(q - pt[j]), r = .028 + .030 * h1(id + pt[j] * 0 + j); dots += smoothstep(r + w, r - w, d); halo += exp(-d * 11); }
        ln += smoothstep(w * 1.7, w * .3, seg(q, pt[1], pt[3])) * smoothstep(1.35, .55, length(pt[1] - pt[3])) + smoothstep(w * 1.7, w * .3, seg(q, pt[1], pt[5])) * smoothstep(1.35, .55, length(pt[1] - pt[5])) + smoothstep(w * 1.7, w * .3, seg(q, pt[7], pt[3])) * smoothstep(1.35, .55, length(pt[7] - pt[3])) + smoothstep(w * 1.7, w * .3, seg(q, pt[7], pt[5])) * smoothstep(1.35, .55, length(pt[7] - pt[5]));
        float md = length(p - Mouse), near_ = 1 + 1.6 * exp(-md * md * 14) * B.w; float3 c = lerp(A.rgb, B.rgb, saturate(n2(q * .35 + 5) * 1.6 - .3)); col += (c * saturate(ln) * .34 + lerp(c, 1, .55) * dots * .85 + c * halo * .055) * dim * near_;
    }
    return Out(col);
}

float4 PS_Poly(V i) : SV_Target
{
    float2 m = P(i), p = m + Rings(m) * .008; float t = Time * .16, s = 6.2 * Zoom; float2 q = p * s, sk = float2(q.x - q.y * .5773503, q.y * 1.1547005), id = floor(sk), f = sk - id; bool upper = f.x + f.y > 1;
    float2 a = id + (upper ? 1 : 0), b = id + float2(1, 0), c = id + float2(0, 1); float3 hh; hh.x = n2(a * .37 + t) + .35 * sin(t * 2 + h1(a) * 40) * .3; hh.y = n2(b * .37 + t) + .35 * sin(t * 2 + h1(b) * 40) * .3; hh.z = n2(c * .37 + t) + .35 * sin(t * 2 + h1(c) * 40) * .3;
    float3 nrm = normalize(float3((hh.x - hh.z) * (upper ? 1 : -1), (hh.x - hh.y) * (upper ? 1 : -1), .55)); float2 mid = (a + b + c) / 3, w2 = float2(mid.x + mid.y * .5, mid.y * .8660254) / s, d = w2 - Mouse; float light = saturate(dot(nrm, normalize(float3(-.5, -.65, .75)))), glow = exp(-dot(d, d) * 9) * .22 * B.w;
    float3 k = lerp(A.rgb, B.rgb, saturate(w2.x / (Res.x / Res.y) * .75 + (hh.x - .5) * .9)); k = lerp(k, C.rgb, smoothstep(.62, .95, n2(mid * .21 - t * .6 + 7)) * .7); return Out(Base.rgb * .30 + k * (.09 + .62 * light * light + glow) * lerp(1.05, .62, i.uv.y));
}

float4 PS_Marble(V i) : SV_Target
{
    float2 m = P(i), p = m * 1.15 * Zoom; float t = Time * .018; p += Pull(m, .25) + Rings(m) * .02; float2 w = float2(fbm(p * 1.3 + t, 5), fbm(p * 1.3 + float2(5.2, 1.3) - t, 5)); float n = fbm(p * 1.1 + w * 2.1 + t, 6), f = fbm(p * 2.6 + w * 1.6 + 9, 5);
    float v1 = pow(1 - abs(2 * n - 1), 26), v2 = pow(1 - abs(2 * f - 1), 34), thick = smoothstep(.35, .75, fbm(p * .9 + 21, 3)); float cloud = smoothstep(.25, .85, fbm(p * 1.8 + w * 1.2 + 3, 5)); float gleam = .55 + .45 * sin((p.x + p.y) * 3.2 - Time * .35 + n * 6);
    float3 col = Base.rgb * .55 + B.rgb * cloud * .15; col += lerp(A.rgb, B.rgb, .4) * pow(cloud, 3) * .10; float3 gold = lerp(C.rgb, 1, .25 * gleam); return Out(col + gold * v1 * thick * (.35 + .75 * gleam) + gold * v2 * .22 * (.4 + .6 * gleam) + C.rgb * exp(-abs(n - .5) * 42) * thick * .10);
}

float4 PS_Code(V i) : SV_Target
{
    float2 m = P(i), p = m; float3 col = Base.rgb * .32;
    [loop] for (int k = 0; k < 3; k++)
    {
        float s = (27 + k * 14) * Zoom, dim = k == 0 ? 1 : k == 1 ? .42 : .20; float2 q = (p + Pull(m, .12)) * float2(s, s * .62) + k * 31, id = floor(q), f = q - id; float2 o = h2(float2(id.x, k * 7 + 3)); float rows = s * .62, T = rows * (1.3 + o.y), y = frac((Time * (3.2 + 5 * o.x) / T) + o.y) * T, back = y - (id.y - k * 31 + 1); if (back < 0) back += T;
        float tail = 7 + 12 * o.x, lit = saturate(1 - back / tail), change = floor(Time * (.6 + 2.5 * h1(id)) + h1(id + 3) * 9); float2 cell = floor(f * float2(6, 8)), g = frac(f * float2(6, 8)); float on = step(.52, h1(cell + id * 3.1 + change * 7.7)) * step(.5, cell.x) * step(cell.x, 4.5) * step(.5, cell.y) * step(cell.y, 6.5); on = max(on, 0) * smoothstep(0, .12, min(min(g.x, 1 - g.x), min(g.y, 1 - g.y)) + .06);
        float head = step(back, 1.0); float3 c = lerp(B.rgb, A.rgb, lit); col += (lerp(c, lerp(C.rgb, 1, .6), head) * on * (lit * lit * .85 + head * .4) + c * lit * lit * .035) * dim;
    }
    return Out(col * lerp(1.05, .7, i.uv.y));
}

float4 PS_Tunnel(V i) : SV_Target
{
    float2 m = P(i), p = Centered(i); p -= float2(sin(Time * .13), cos(Time * .11)) * .05 + (Mouse - float2(Res.x / Res.y, 1) * .5) * .10 * B.w; p += Rings(m) * .010; float l = max(length(p), .001), a = atan2(p.y, p.x) + .35 * sin(Time * .05), z = .34 / l, t = Time * .55; float turn = a / 6.28318 * 20 + z * .06; float3 col = Base.rgb * .30;
    float seg_ = floor(turn), fs = abs(frac(turn) - .5), zz = z * 3.6 * Zoom + t * 1.6, ring = floor(zz), fz = frac(zz); float2 o = h2(float2(fmod(seg_ + 40, 20), ring)); float w = .5 - fs; float fog = exp(-max(z - .5, 0) * .22), aw = .010 / l * .25;
    float panel = smoothstep(.04, .07 + aw, w) * smoothstep(.05, .09, fz) * smoothstep(.95, .91, fz), on = step(.74, o.x) * (.45 + .55 * sin(Time * (.5 + o.y) + o.y * 40)); float3 c = lerp(A.rgb, B.rgb, o.y); if (o.x > .92) c = C.rgb;
    col += panel * (Base.rgb * .25 + lerp(B.rgb, A.rgb, .3) * .045 + c * max(on, 0) * .42) * fog; float rl = smoothstep(.06, .0, min(fz, 1 - fz)); col += lerp(A.rgb, 1, .3) * rl * step(.75, frac(ring * .25 + .01)) * .75 * fog; col += (lerp(C.rgb, 1, .45) * exp(-l * 19) * .85 + A.rgb * exp(-l * 6) * .22);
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
    float4 Fx;                                  // page style, light under the mouse (0-1), and where that light is (pixels)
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
        int mode = (int)Fx.x; float2 rel = (px - Area.xy) / max(Area.zw - Area.xy, 1); float f = Slide == 0 || mode != 0 ? Fade : saturate(Fade * 1.6 - rel.y * .6); // 0: what's further down follows a little later
        float e = 1 - pow(1 - f, 3); float2 from = px;
        if (Slide != 0) { if (mode < 2) from.y -= Slide * (mode == 0 ? 1.8 : 1) * (1 - e); else if (mode == 2) from.x -= Slide * 3.2 * (1 - e); else if (mode == 3) { float2 mid = (Area.xy + Area.zw) * .5; from = mid + (px - mid) / lerp(.955, 1, e); } }
        float4 a = Page.SampleLevel(Lin, from / Win, 0), b = Old.SampleLevel(Lin, px / Win, 0);
        if (any(from < Area.xy) || any(from >= Area.zw)) a = 0;
        // a plain fade keeps what's the same on both rock steady; a page change lets the old one leave first
        ui = Slide == 0 ? lerp(b, a, e) : a * smoothstep(.05, .9, f) + b * (1 - smoothstep(0, .5, Fade)) * (1 - smoothstep(.05, .9, f));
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
    if (Fx.y > 0) { float2 d = (px - Fx.zw) / Win.y; float near_ = exp(-dot(d, d) * 34) * Fx.y, panel = smoothstep(.15, .5, ui.a); c += (lerp(A.rgb, 1, .35) * .050 * panel * (1 - lum) + ui.rgb * .55 * (1 - ui.a * ui.a)) * near_; } // panels and their edges catch the light
    c = lerp(Tint.rgb, c, smoothstep(0, .6, Open));
    c += (h1(px + frac(Now) * 91) + h1(px + 37) - 1) / 255;   // hides the steps in dark gradients
    return float4(c, 1);
}


// ---- clips: the screen as brightness and color the way video stores it (BT.709), and as it is
float4 PS_Luma(V i) : SV_Target { return dot(Media.Sample(Lin, i.uv).rgb, float3(.18259, .61423, .06201)) + 16 / 255.; }
float4 PS_Chroma(V i) : SV_Target { float3 c = Media.Sample(Lin, i.uv).rgb; return float4(dot(c, float3(-.10064, -.33857, .43922)), dot(c, float3(.43922, -.39894, -.04027)), 0, 0) + 128 / 255.; }
float4 PS_Plain(V i) : SV_Target { return float4(Media.Sample(Lin, i.uv).rgb, 1); }

// ---- the aim trainer: a room, targets, the crosshair and the numbers
cbuffer AimRoom : register(b1)
{
    float4 AimView;    // window size, tan of half the vertical view, seconds
    float4 AimFwd, AimRight, AimUp;
    float4 AimAcc;     // accent color, w: how dark the room is (0-1)
    float4 AimBox;     // half size of the room; w: brightness of the message
    float4 AimHudAt, AimCardAt, AimCrossAt; // x, y, w, h in pixels
    float4 AimAt[8];   // direction * distance, w: radius
    float4 AimLook[8]; // color, w: 0 hidden, 1 a target, above 1 just hit and fading
};
Texture2D AimHud : register(t0); Texture2D AimCard : register(t1); Texture2D AimCross : register(t2);
float4 AimPaste(Texture2D t, float4 at, float2 px) { float2 q = (px - at.xy) / max(at.zw, 1); return all(q > 0) && all(q < 1) ? t.SampleLevel(Lin, q, 0) : 0; }
float3 AimWalls(float3 d, out float dist)
{
    float3 t = (sign(d) * AimBox.xyz) / d; dist = min(t.x, min(t.y, t.z)); float3 p = d * dist, n = step(t, dist.xxx); float2 q = n.x > 0 ? p.zy : n.y > 0 ? p.xz : p.xy;
    float2 w = fwidth(q); w = max(w, 1e-4); if (max(w.x, w.y) > 1) w = .05;
    float2 a = abs(frac(q / 2 + .5) - .5) * 2, b = abs(frac(q / .5 + .5) - .5) * .5; float big = max(1 - smoothstep(.012, .012 + w.x * 1.6, a.x), 1 - smoothstep(.012, .012 + w.y * 1.6, a.y)), small_ = max(1 - smoothstep(0, w.x * 1.3, b.x), 1 - smoothstep(0, w.y * 1.3, b.y));
    float up = p.y / AimBox.y; float3 base = lerp(float3(.050, .066, .082), float3(.115, .142, .165), saturate(.5 + up * .5)); base = n.y > 0 ? (d.y < 0 ? float3(.042, .054, .066) : float3(.10, .125, .145)) : base;
    float corner = min(min(AimBox.x - abs(p.x) + n.x * 9, AimBox.y - abs(p.y) + n.y * 9), AimBox.z - abs(p.z) + n.z * 9); base *= .45 + .55 * smoothstep(0, 3.2, corner);
    base += AimAcc.rgb * (big * .11 + small_ * .018) * (n.z > 0 && d.z > 0 ? 1.25 : .8); float2 c = p.xy / AimBox.xy; if (n.z > 0 && d.z > 0) base += AimAcc.rgb * .055 * exp(-dot(c, c) * 2.2);
    return base * lerp(1, .35, AimAcc.w);
}
float4 PS_Aim(V i) : SV_Target
{
    float2 px = i.uv * AimView.xy, s = (px - AimView.xy * .5) / (AimView.y * .5) * AimView.z; float3 d = normalize(AimFwd.xyz + AimRight.xyz * s.x - AimUp.xyz * s.y);
    float dist; float3 c = AimWalls(d, dist); float pix = AimView.z * 2 / AimView.y;
    [loop] for (int k = 0; k < 8; k++)
    {
        float4 o = AimAt[k], l = AimLook[k]; if (l.w <= 0) continue; float along = dot(o.xyz, d), far_ = length(o.xyz); if (along <= 0) continue; float off = length(o.xyz - d * along), r = o.w, hit = saturate(l.w - 1);
        c += l.rgb * .16 * exp(-max(0, off - r) / r * 1.7) * (1 - hit);
        if (hit > 0) { float ring = r * (1 + hit * 1.6), w = r * .16 * (1 - hit) + pix * along; c += l.rgb * exp(-pow((off - ring) / w, 2)) * (1 - hit) * 1.2; continue; }
        float cover = saturate((r - off) / (pix * along) + .5); if (cover <= 0) continue; float in_ = sqrt(max(0, r * r - off * off)); float3 n = normalize(d * (along - in_) - o.xyz);
        float3 sun = normalize(float3(-.45, .8, -.55)); float diff = saturate(dot(n, sun)) * .75 + .30 + .12 * n.y, rim = pow(1 - saturate(-dot(n, d)), 3), spec = pow(saturate(dot(reflect(d, n), sun)), 40);
        c = lerp(c, l.rgb * diff + (l.rgb * .5 + .5) * rim * .55 + spec * .55, cover);
    }
    c = 1 - exp(-c * 1.5); c = pow(abs(c), .92); c += (h1(px + frac(AimView.w) * 71) - .5) / 255;
    float4 m = AimPaste(AimCard, AimCardAt, px); c = c * (1 - m.a * AimBox.w) + m.rgb * AimBox.w; m = AimPaste(AimHud, AimHudAt, px); c = c * (1 - m.a) + m.rgb; m = AimPaste(AimCross, AimCrossAt, px); c = c * (1 - m.a) + m.rgb;
    return float4(saturate(c), 1);
}

// ================================================================== the monitor test

cbuffer GearTest : register(b1)
{
    float4 TestView;   // window size, which test, how far things have moved in dots
    float4 TestColor;
    float4 TestHudAt;
    float4 TestMore;   // how much of the label shows, size of a dot on this desktop, -, -
};
Texture2D TestHud : register(t0);

float TestShape(float2 q, float u)
{
    float2 a = abs(q - float2(70, 0) * u) - float2(58, 26) * u; float body = max(a.x, a.y);            // a plain block
    float tail = max(abs(q.x + 62 * u) - 34 * u, abs(q.y) - 26 * u); tail = max(tail, -(fmod(abs(q.x) + 200 * u, 12 * u) - 6 * u) - 0); // and stripes behind it
    return min(body, tail);
}
float4 PS_Test(V i) : SV_Target
{
    float2 size = TestView.xy, px = floor(i.uv * size); float u = TestMore.y; int mode = (int)(TestView.z + .5); float3 c = 0;
    if (mode == 0) c = TestColor.rgb;
    else if (mode == 1)
    {
        float bands = 3, band = floor(px.y / size.y * bands); c = band < .5 ? .03 : band < 1.5 ? .36 : .82; float every = 560 * u, x = px.x - TestView.w * (band < .5 ? 1 : band < 1.5 ? 1 : 1) + every * 64; float2 q = float2(fmod(x, every) - every * .5, px.y - (band + .5) * size.y / bands);
        float3 ink = band < .5 ? .75 : band < 1.5 ? float3(1, 1, 1) : .06; if (TestShape(q, u) < 0) c = ink; q.y += 78 * u; if (abs(q.y) < 14 * u && abs(q.x) < 120 * u) c = band < 1.5 ? float3(.95, .25, .2) : float3(.1, .2, .75); // a color, because some fade slower
        float l = fmod(px.y, size.y / bands); if (l < 1) c = .5;
    }
    else if (mode == 2)
    {
        float2 cell = floor(px / size * float2(4, 1)); float x = fmod(px.x, 2), y = fmod(px.y, 2);
        c = cell.x < .5 ? fmod(x + y, 2) : cell.x < 1.5 ? x : cell.x < 2.5 ? y : step(.5, frac(length(px - float2(size.x * .875, size.y * .5)) * .25)); if (abs(fmod(px.x + size.x * .125, size.x * .25) - size.x * .125) < 1) c = float3(1, 0, 0);
    }
    else if (mode == 3)
    {
        bool top = px.y < size.y * .5; float n = 20, k = floor(px.x / size.x * n); float2 q = float2(frac(px.x / size.x * n), frac(px.y / size.y * 2)); bool in_ = q.x > .15 && q.x < .85 && q.y > .32 && q.y < .68; c = top ? (in_ ? (k + 1) / 255 : 0) : (in_ ? 1 - (n - k) / 255 : 1);
    }
    else if (mode == 4)
    {
        float r = floor(px.y / size.y * 4), v = px.x / (size.x - 1); c = r < .5 ? v : r < 1.5 ? float3(v, 0, 0) : r < 2.5 ? float3(0, v, 0) : float3(0, 0, v);
    }
    else c = TestColor.rgb;
    float2 h = (px - TestHudAt.xy) / max(TestHudAt.zw, 1); if (all(h > 0) && all(h < 1)) { float4 m = TestHud.SampleLevel(Lin, h, 0) * TestMore.x; c = c * (1 - m.a) + m.rgb; }
    return float4(c, 1);
}
