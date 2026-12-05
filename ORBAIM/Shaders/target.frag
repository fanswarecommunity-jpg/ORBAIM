#version 330 core
in vec3 vWorldPos;
in vec3 vNormal;

uniform vec3 uBaseColor;
uniform vec3 uEmissiveColor;
uniform float uHitFlash;
uniform vec3 uCameraPos;
uniform vec3 uLightDir;
uniform vec3 uAmbientColor;
uniform vec3 uLightColor;
uniform vec3 uFogColor;
uniform float uAmbientStrength;

out vec4 FragColor;

void main()
{
    vec3 N = normalize(vNormal);
    vec3 L = normalize(-uLightDir);
    vec3 V = normalize(uCameraPos - vWorldPos);
    vec3 H = normalize(L + V);

    float diff = max(dot(N, L), 0.0);
    float hemi = clamp(N.y * 0.5 + 0.5, 0.0, 1.0);
    float spec = pow(max(dot(N, H), 0.0), 48.0);
    float fresnel = pow(1.0 - max(dot(N, V), 0.0), 3.0);

    vec3 hemiAmbient = mix(uAmbientColor * 0.65, uLightColor * 0.90, hemi);
    vec3 ambient = uBaseColor * hemiAmbient * max(0.28, uAmbientStrength);
    vec3 diffuse = uBaseColor * uLightColor * diff * 0.78;
    vec3 specular = uLightColor * spec * 0.44;
    vec3 rim = uEmissiveColor * fresnel * 0.68;

    vec3 color = ambient + diffuse + specular + rim;
    float dist = length(vWorldPos - uCameraPos);
    float fog = clamp((dist - 16.0) / 62.0, 0.0, 0.58);
    color = mix(color, uFogColor, fog);
    color = mix(color, vec3(1.0), clamp(uHitFlash, 0.0, 1.0));
    FragColor = vec4(color, 1.0);
}

