namespace BadFacility.Rendering;

internal static class Shaders
{
    public const string Vertex = """
        layout(location=0) in vec3 aPosition; layout(location=1) in vec3 aNormal; layout(location=2) in vec2 aUv; layout(location=3) in vec4 aColor;
        uniform mat4 uViewProjection; uniform vec3 uMove; uniform vec3 uShift; uniform vec2 uTurn;
        out vec3 vWorld; out vec3 vNormal; out vec2 vUv; out vec3 vColor;
        void main() {
            // Where it is in the station, and where it is in the picture. They differ when storeys are pulled apart.
            vec3 p = vec3(aPosition.x * uTurn.x + aPosition.z * uTurn.y, aPosition.y, aPosition.z * uTurn.x - aPosition.x * uTurn.y);
            vNormal = vec3(aNormal.x * uTurn.x + aNormal.z * uTurn.y, aNormal.y, aNormal.z * uTurn.x - aNormal.x * uTurn.y);
            vWorld = p + uMove; vUv = aUv; vColor = aColor.rgb;
            gl_Position = uViewProjection * vec4(vWorld + uShift, 1.0);
        }
        """;

    public const string Fragment = """
        in vec3 vWorld; in vec3 vNormal; in vec2 vUv; in vec3 vColor;
        uniform vec3 uEye; uniform vec3 uShift; uniform vec2 uBetween; uniform vec3 uTint; uniform vec3 uAmbient; uniform vec3 uTorch;
        uniform sampler2D uColor; uniform sampler2D uNormal; uniform sampler2D uOrm;
        uniform int uMode;    // 0 textured, 1 one colour, 2 clay, 3 colours of the vertices, 4 a lamp that burns
        uniform int uLook;    // 0 and 1 cut open, 2 outside, 3 inside
        uniform vec4 uLampAt[16]; uniform vec3 uLampColor[16]; uniform vec4 uLampWay[16]; uniform int uLampCount;
        uniform vec2 uWater;  // how much of the daylight comes down through the sea, and how thick the water is, per metre. Zero in the air
        uniform vec3 uDeep;   // the colour in which everything far away ends
        out vec4 oColor;
        vec3 finish(vec3 c) { c *= 0.9; c = (c * (2.51 * c + 0.03)) / (c * (2.43 * c + 0.59) + 0.14); return pow(clamp(c, 0.0, 1.0), vec3(1.0 / 2.2)); }
        void main() {
            if (vWorld.y > uBetween.y || vWorld.y < uBetween.x) discard;
            if (uMode == 1) { oColor = vec4(uTint, 1.0); return; }
            if (uMode == 4) { oColor = vec4(finish(mix(uDeep, vColor * 3.5, exp(-uWater.y * 0.6 * length(uEye - vWorld)))), 1.0); return; }
            vec3 n = normalize(vNormal), base = vColor, view = normalize(uEye - uShift - vWorld);
            float rough = 0.8, metal = 0.0, hollow = 1.0;
            if (uMode == 0) {
                vec4 picture = texture(uColor, vUv);
                if (picture.a < 0.5) discard;
                base *= picture.rgb;
                vec3 orm = texture(uOrm, vUv).rgb; hollow = orm.r; rough = orm.g; metal = orm.b;
                vec3 dx = dFdx(vWorld), dy = dFdy(vWorld); vec2 tx = dFdx(vUv), ty = dFdy(vUv);
                // V runs down the picture, green points up it.
                vec3 t = dx * ty.y - dy * tx.y, b = dx * ty.x - dy * tx.x;
                float d = tx.x * ty.y - tx.y * ty.x, size = max(dot(t, t), dot(b, b));
                if (size > 1e-22) { vec3 bump = texture(uNormal, vUv).xyz * 2.0 - 1.0; n = normalize(n * bump.z + (t * bump.x + b * bump.y) * sign(d) * inversesqrt(size)); }
            } else if (uMode == 2) { float m = max(vColor.r, max(vColor.g, vColor.b)); base = vec3(0.62) * (0.5 + 0.5 * m); }
            float shine = exp2(10.0 * (1.0 - rough) + 1.0), strong = (shine + 8.0) / 60.0 * (1.0 - rough);
            vec3 mirror = mix(vec3(0.04), base, metal), dull = base * (1.0 - metal * 0.6), light;
            if (uLook < 2) {
                vec3 sky = mix(vec3(0.55, 0.52, 0.50), vec3(1.0, 1.0, 1.02), n.y * 0.5 + 0.5);
                light = base * hollow * (sky * 1.15 + vec3(1.0, 0.93, 0.82) * max(dot(n, normalize(vec3(-0.45, 0.65, 0.6))), 0.0) * 1.1);
            } else if (uLook == 2 && uWater.x <= 0.0) {
                vec3 sun = normalize(vec3(0.45, 0.62, 0.60)), sky = mix(vec3(0.34, 0.34, 0.31), vec3(0.58, 0.66, 0.78), n.y * 0.5 + 0.5);
                light = base * hollow * (sky * 0.8 + vec3(1.8, 1.65, 1.4) * max(dot(n, sun), 0.0)) + mirror * pow(max(dot(n, normalize(sun + view)), 0.0), shine) * strong;
            } else {
                light = base * hollow * uAmbient * (0.75 + 0.25 * n.y);
                // In the sea, a dim blue light comes from above and a little from everywhere.
                if (uWater.x > 0.0) light = base * hollow * uWater.x * vec3(0.50, 0.82, 1.0) * (0.24 + 0.16 * n.y + 1.3 * max(dot(n, normalize(vec3(0.62, 0.62, 0.48))), 0.0));
                for (int i = 0; i < uLampCount; i++) {
                    vec3 to = uLampAt[i].xyz - vWorld; float far = length(to); to /= far;
                    float edge = max(1.0 - pow(far / uLampAt[i].w, 4.0), 0.0), turned = max(dot(n, to), 0.0);
                    float spread = mix(1.0, 0.35 + 0.65 * max(dot(-to, uLampWay[i].xyz), 0.0), uLampWay[i].w);
                    vec3 here = uLampColor[i] * edge * edge * spread / (far * far + 0.25);
                    light += here * (dull * turned + mirror * pow(max(dot(n, normalize(to + view)), 0.0), shine) * strong * turned);
                }
                // The lamp on the helmet shines where one looks.
                vec3 to = uEye - vWorld; float far = length(to), cone = smoothstep(0.80, 0.97, dot(-to / far, uTorch));
                light += vec3(1.0, 0.96, 0.88) * 9.0 * cone / (far * far + 2.5) * (dull * max(dot(n, to / far), 0.0) + mirror * pow(max(dot(n, view), 0.0), shine) * strong);
            }
            if (uWater.y > 0.0) light = mix(uDeep, light, exp(-uWater.y * length(uEye - vWorld)));
            oColor = vec4(finish(light), 1.0);
        }
        """;
}
