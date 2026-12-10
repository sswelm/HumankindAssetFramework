// HAF's shader for the map's tile yield icons: the vertex and icon programs of the game's
// "Amplitude/ParticleRenderFeedback Implementation" (ICON variant), rebuilt from its compiled code, plus what
// only a shader can do: icons that stand up and face the camera, clean edges, and an amount drawn as one
// icon with its number. Plain HLSL, no Unity include: every input is bound by the NAME the game sets.
//
// With HAF_EXACT defined the additions are compiled out, and what is left must draw what the game's own
// programs draw (tools/yield_shader_drill.sh compares the two).

// ---- what the game binds (names and types from the game shader's own parameter table) ----
int _VisualLayerIndex;
float _IconSize;
float _IconAltitude;
float4 _EncodingCamera0NearFarFovAspect;
float4 _EncodingCamera0Position;
float4 _EncodingCamera0XAxis;
float4 _EncodingCamera0YAxis;
float4 _EncodingCamera0ZAxis;
float4 _VisualContent_TexelInfo;
float4x4 _CameraWorldToClipMatrix;
Texture2D<uint> _VisualContent;
StructuredBuffer<float4> _AtlasTexCoords;
StructuredBuffer<uint> _GlobalIndex;
Texture2D _MainTex;
SamplerState sampler_MainTex;

// ---- HAF's own ----
float _HafStand;          // 0 = flat on the ground, as the game draws; 1 = facing the camera
float4 _HafNumber;        // a larger amount's number, in cell units: x, y = centre, z = digit height, w = from one digit to the next, in digit heights
float _HafDigitBox;       // a digit's picture on the sheet, width over height: wider than the step, so only its middle shows
float4 _HafDigits[10];    // the ten digits on the sheet: xy = min, zw = max, in sheet UV
float _HafMark;           // an amount at or above this is a cluster cell: drawn as it is, without a number

struct HafVaryings
{
    float4 position : SV_Position;
    float4 color : COLOR0;
    float4 uv : TEXCOORD0;      // xy = sheet UV (runs past the cell), zw = the game's 3 x local
    float4 rect : TEXCOORD1;    // the cell in sheet UV: xy = min, zw = max
    float4 number : TEXCOORD2;  // x = amount, y = amount before, z = district flag, w = time
    float2 local : TEXCOORD3;   // 0..1 across the cell; the quad runs -0.3..1.3 by -0.7..1.7
};

uint HafWord(uint x, uint y)
{
    return _VisualContent.Load(int3(x, y, 0)).x;
}

// The game's two-word direction: an octahedral code, 16 bits a component.
float3 HafDirection(uint word)
{
    float2 e = float2(word & 0xffffu, word >> 16) * asfloat(0x38000080) - 1.0;
    float z = 1.0 - abs(e.x) - abs(e.y);
    float2 sign2 = float2(e.x >= 0.0 ? 1.0 : -1.0, e.y >= 0.0 ? 1.0 : -1.0);
    float2 folded = (1.0 - abs(e.yx)) * sign2;      // below the fold each takes the OTHER's rest
    float2 xy = z >= 0.0 ? e : folded;
    return normalize(float3(xy, z));
}

HafVaryings HafVertex(uint vertexId : SV_VertexID)
{
    HafVaryings o = (HafVaryings)0;
    uint particle = vertexId / 6u;
    uint layerBase = (uint)(_VisualLayerIndex << 2) + 256u;
    uint count2 = _GlobalIndex[layerBase + 1u];
    if (particle < (count2 >> 1))
    {
        uint corner = vertexId - particle * 6u;
        uint slot = particle * 2u + _GlobalIndex[layerBase];
        uint shift = (uint)_VisualContent_TexelInfo.x;
        uint mask = (1u << shift) - 1u;
        uint at = HafWord(slot & mask, slot >> shift) & 0x00fffffcu;
        uint x0 = at & mask, y0 = at >> shift;
        uint w0 = HafWord(x0, y0);
        uint w1 = HafWord(x0 + 1u, y0);
        uint w2 = HafWord(x0 + 2u, y0);
        uint w3 = HafWord(x0 + 3u, y0);
        uint at4 = at + 4u, at8 = at + 8u;
        uint x4 = at4 & mask, y4 = at4 >> shift;
        uint x8 = at8 & mask, y8 = at8 >> shift;
        uint w4 = HafWord(x4, y4);
        uint w5 = HafWord(x4 + 1u, y4);
        uint w6 = HafWord(x4 + 2u, y4);
        uint w7 = HafWord(x4 + 3u, y4);
        uint w8 = HafWord(x8, y8);
        uint w9 = HafWord(x8 + 1u, y8);
        uint w10 = HafWord(x8 + 2u, y8);
        uint w11 = HafWord(x8 + 3u, y8);

        // The particle's place: a pixel and a depth of the "encoding camera", back to the world.
        float depth = (float)(w0 & 0x00ffffffu) * asfloat(0x34000001);
        uint step = (w0 >> 27) & 3u;
        float push = (float)(step * step * 5u) + 2.5;
        float range = (_EncodingCamera0NearFarFovAspect.y - _EncodingCamera0NearFarFovAspect.x) + push;
        float far = depth * range + _EncodingCamera0NearFarFovAspect.x;
        float2 screen = (float2(w1 & 0xffffu, w1 >> 16) * asfloat(0x38000080) - 1.0) * _EncodingCamera0NearFarFovAspect.z;
        screen.x *= _EncodingCamera0NearFarFovAspect.w;
        float along = far - push;
        float3 world = _EncodingCamera0ZAxis.xyz * along + _EncodingCamera0Position.xyz;
        float2 side = far * screen;
        world = _EncodingCamera0XAxis.xyz * side.x + world;
        world = _EncodingCamera0YAxis.xyz * side.y + world;

        float2 size = min(float2(w7 >> 16, w2 >> 16) * asfloat(0x3b7a00fa), 1.6);
        float district = (float)w10;
        float halfWidth = district != 0.0 ? 1.2 : 0.8;
        float sx = (corner & 1u) != 0u ? halfWidth : -halfWidth;
        float sy = (corner == 0u || corner >= 4u) ? 1.2 : -1.2;
        float3 up = HafDirection(w4);
        float3 right = HafDirection(w5);

#ifndef HAF_EXACT
        bool turned = false;
        if (_HafStand > 0.0)
        {
            // The camera's own axes, from the rows of its world-to-clip matrix. Row 3 is the camera's forward
            // (the game's projection is a perspective). Rows 0 and 1 are its right and up, with some forward
            // mixed in when the projection is off its centre (the game jitters it, and can magnify a part of
            // the screen): that part is taken out. The sign of each is settled against the world: the camera
            // looks down on the map, and a view is not mirrored.
            float3 camRight = _CameraWorldToClipMatrix[0].xyz;
            float3 camUp = _CameraWorldToClipMatrix[1].xyz;
            float3 camForward = _CameraWorldToClipMatrix[3].xyz;
            float forwardLength = length(camForward);
            if (forwardLength > 0.0001)
            {
                camForward /= forwardLength;
                camRight -= camForward * dot(camRight, camForward);
                camUp -= camForward * dot(camUp, camForward);
            }
            camRight = normalize(camRight);
            camUp = normalize(camUp);
            if (camUp.y < 0.0) camUp = -camUp;
            if (forwardLength > 0.0001 && dot(cross(camRight, camUp), camForward) < 0.0) camRight = -camRight;
            float3 flat = cross(camRight, float3(0.0, 1.0, 0.0));
            float flatLength = length(flat);
            if (flatLength > 0.0001)
            {
                right = camRight;
                up = normalize(lerp(flat / flatLength, camUp, saturate(_HafStand)));
                turned = true;
            }
        }
#endif

        float3 vertex = right * sx * size.x + world;
        vertex = up * sy * size.y + vertex;
#ifdef HAF_EXACT
        vertex.z += _IconAltitude;
#else
        // The game shifts the picture along the map's z, which is a yield icon's own "up" while it lies flat.
        // Turned to the camera, the same shift is along the icon's up: it turns with the icon.
        if (turned) vertex += up * _IconAltitude; else vertex.z += _IconAltitude;
#endif

        float4 rect = _AtlasTexCoords[w3 & 0xffffu];
        float2 local = float2(sx, sy) + 0.5;
        o.uv.xy = local * (rect.zw - rect.xy) + rect.xy;
        o.uv.zw = local * 3.0;
        o.local = local;
        bool placing = 0.0 < district;
        o.number.x = (float)((int)w8 - 100);
        o.number.y = placing ? (float)((int)w9 - 100) : 0.0;
        o.number.z = placing ? district : 0.0;
        o.number.w = placing ? (float)w11 * 0.01 : 0.0;
        o.position = mul(_CameraWorldToClipMatrix, float4(vertex, 1.0));
        float strength = (float)(w6 >> 24) * asfloat(0x3b808081);
        o.color = strength * float4((float)(w6 & 255u) * asfloat(0x3b808081), (float)((w6 >> 8) & 255u) * asfloat(0x3b808081),
            (float)((w6 >> 16) & 255u) * asfloat(0x3b808081), (float)(w3 >> 24) * asfloat(0x3b808081));
        o.rect = rect;
    }
    return o;
}

// Six places inside the pixel: i/6 across, the bit-reversed i+1 down (the game's own pattern).
float2 HafTap(uint i)
{
    uint n = i + 1u;
    float reversed = (float)(((n & 1u) << 2) | (n & 2u) | ((n & 4u) >> 2)) * 0.125;
    return float2((float)i * asfloat(0x3e2aaaab), reversed) - 0.5;
}

bool HafInside(float2 p, float2 low, float2 high)
{
    return p.x >= low.x && p.y >= low.y && p.x <= high.x && p.y <= high.y;
}

#ifdef HAF_EXACT

// The game's icon program, as compiled: the window of _IconSize round the cell's centre shows the cell.
float4 HafFragment(HafVaryings i) : SV_Target
{
    int amount = (int)round(i.number.x);
    if (amount == 0 && i.number.z <= 0.1) return 0;
    float2 dx = ddx(i.uv.xy), dy = ddy(i.uv.xy);
    float2 span = i.rect.zw - i.rect.xy;
    float2 centre = i.rect.xy + span * 0.5;
    bool inCell = HafInside(i.uv.xy, i.rect.xy, i.rect.zw);
    float2 low = centre - _IconSize * 0.5, high = centre + _IconSize * 0.5;
    float4 sum = 0;
    for (uint t = 0u; t < 6u; t++)
    {
        if (inCell)
        {
            float4 c = 0;
            if (_IconSize != 0.0)
            {
                float2 h = HafTap(t);
                float2 p = i.uv.xy + h.x * dx + h.y * dy;
                if (HafInside(p, low, high))
                    c = _MainTex.SampleLevel(sampler_MainTex, (p - low) * span / _IconSize + i.rect.xy, 0);
            }
            sum += c;
        }
    }
    float4 mean = sum * asfloat(0x3e2aaaab);
    return float4(mean.a * mean.rgb * i.color.rgb, min(mean.a, i.color.a));
}

#else

// A rectangle of the sheet at a place inside it (0..1 both ways), premultiplied; nothing outside it.
float4 HafCell(float2 cellMin, float2 cellSpan, float2 at)
{
    if (!HafInside(at, 0.0, 1.0)) return 0;
    float4 c = _MainTex.SampleLevel(sampler_MainTex, cellMin + at * cellSpan, 0);
    return float4(c.rgb * c.a, c.a);
}

// What our own layer draws. A cluster cell (the amount is _HafMark or more) as it is painted; any other amount
// as its cell, one icon, with the amount written over it. Six samples a pixel as the game takes them, but
// each multiplied by its own alpha before they are averaged: the game multiplies the averages, which darkens
// every edge.
float4 HafFragment(HafVaryings i) : SV_Target
{
    int amount = (int)round(i.number.x);
    if (amount <= 0) return 0;
    float2 dx = ddx(i.local), dy = ddy(i.local);
    float2 span = i.rect.zw - i.rect.xy;
    bool cluster = (float)amount >= _HafMark;

    uint value = (uint)amount;
    uint digits = value >= 100u ? 3u : (value >= 10u ? 2u : 1u);
    float2 digitSize = float2(_HafNumber.z * _HafNumber.w, _HafNumber.z);
    float2 numberMin = _HafNumber.xy - float2(digitSize.x * (float)digits, digitSize.y) * 0.5;

    float4 sum = 0;
    for (uint t = 0u; t < 6u; t++)
    {
        float2 h = HafTap(t);
        float2 p = i.local + h.x * dx + h.y * dy;
        float4 c = HafCell(i.rect.xy, span, p);
        if (!cluster && digitSize.y > 0.0 && _HafDigitBox > 0.0)
        {
            // q.x counts digits from the left. A digit's picture is wider than a digit's step, so a picture
            // reaches into the steps beside its own, and the first and the last reach past the number's ends.
            // Each place takes the digit of its own step and, under it, the one of the nearer neighbour: two
            // neighbours' rims run into one another, and neither is cut where the steps meet.
            float2 q = (p - numberMin) / digitSize;
            float shown = _HafNumber.w / _HafDigitBox;
            float reach = (1.0 / shown - 1.0) * 0.5;
            if (q.y >= 0.0 && q.y <= 1.0 && q.x >= -reach && q.x < (float)digits + reach)
            {
                float step = floor(q.x);
                float beside = step + (q.x - step < 0.5 ? -1.0 : 1.0);
                for (int k = 0; k < 2; k++)
                {
                    float place = k == 0 ? beside : step;
                    if (place < 0.0 || place >= (float)digits) continue;
                    uint fromLeft = (uint)place;
                    uint power = fromLeft + 1u == digits ? 1u : (fromLeft + 2u == digits ? 10u : 100u);
                    float4 r = _HafDigits[(value / power) % 10u];
                    float4 g = HafCell(r.xy, r.zw - r.xy, float2((q.x - place - 0.5) * shown + 0.5, q.y));
                    c = g + c * (1.0 - g.a);
                }
            }
        }
        sum += c;
    }
    // the particle's own tint and fade as the game applies them, so our icons fade in and out with the game's
    float4 mean = sum * asfloat(0x3e2aaaab);
    return float4(mean.rgb * i.color.rgb, min(mean.a, i.color.a));
}

#endif
