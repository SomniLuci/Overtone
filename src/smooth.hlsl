// The moving colours without steps. A screen knows only 256 levels, and dark colours that change slowly over a whole window show
// every one of them as a ring. So the colours are worked out far finer than that and arrive in two small pictures, one for whole
// levels and one for what lies between them; only here, at the very end, they become levels of the screen, each point
// rounded up or down by chance, so that the eye sees the exact colour in between.
sampler2D high : register(s1);
sampler2D low : register(s2);
sampler2D noise : register(s3);
float2 tiles : register(c0); // how often the noise fits into the window, one point of it on each point of the screen
float force : register(c1);

static const float2 size = float2(160, 90); // points in the small pictures

float3 at(float2 q) { return tex2D(high, q).rgb + tex2D(low, q).rgb / 256; }

float4 main(float2 uv : TEXCOORD) : COLOR
{
    float2 p = uv * size - 0.5, f = frac(p), q = (p - f + 0.5) / size, s = 1 / size; // between the points by hand: graphics cards do that only coarsely, and Windows without one not at all
    float3 c = lerp(lerp(at(q), at(q + float2(s.x, 0)), f.x), lerp(at(q + float2(0, s.y)), at(q + s), f.x), f.y);
    float3 n = tex2D(noise, frac(uv * tiles)).rgb * 2 - 1;
    return float4(c + n * force, 1);
}