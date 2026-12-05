#version 330 core
in vec3 vLocalDir;

uniform vec3 uSkyTopColor;
uniform vec3 uSkyHorizonColor;
uniform vec3 uSunGlowColor;
uniform vec3 uLightDir;

out vec4 FragColor;

void main()
{
    vec3 dir = normalize(vLocalDir);
    float horizonBlend = pow(1.0 - clamp(abs(dir.y), 0.0, 1.0), 2.4);
    float upperMix = clamp(dir.y * 0.5 + 0.5, 0.0, 1.0);
    vec3 sky = mix(uSkyHorizonColor, uSkyTopColor, smoothstep(0.45, 0.95, upperMix));
    sky = mix(sky, uSkyHorizonColor * 1.15, horizonBlend * 0.65);

    vec3 sunDir = normalize(-uLightDir);
    float sunDot = max(dot(dir, sunDir), 0.0);
    float halo = pow(sunDot, 12.0) * 0.45 + pow(sunDot, 96.0) * 0.95;
    sky += uSunGlowColor * halo;

    FragColor = vec4(sky, 1.0);
}
