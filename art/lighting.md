# 光照与环境配置（Lighting）

## 环境与天空
- **IBL 环境贴图**：`assets/lighting/overcast-street.hdr`（512×256 Radiance RGBE HDR），经 `THREE.PMREMGenerator` 生成 `scene.environment`，为湿青石路面、车漆、枪钢、黄铜与窗玻璃提供一致的雨后阴天反射。
- **天空背景**：`scene.background = cache.skyTexture`，`backgroundBlurriness = 0.08`，`backgroundIntensity = 0.85`。
- **大气雾**：`THREE.FogExp2('#6d7a82', 0.0115)`，呈现阴天雨后湿润冷灰层次，不再使用原版偏绿强雾。

## 灯光组合
- **半球环境光**：`HemisphereLight('#c4d3de', '#3b4042', 0.78)`，保证背光面与建筑侧面保持可读细节，不靠压黑遮丑。
- **主方向光**：`DirectionalLight('#eef4f8', 1.85)`，位于 `(-14, 26, 12)`，开启 `PCFSoftShadowMap`（`2048×2048`，`bias = -0.0005`），覆盖近中景木箱、车辆、建筑与角色，建立落地阴影。
- **局部暖色点光源**：沿三段街区关键路灯放置 6 盏 `PointLight('#ffbd72', 4.5, 16, 1.7)`，与阴冷天空形成冷暖对比并在湿润路面形成局部反光。
- **角色接地补强**：每个角色脚底附加柔和接触阴影圆盘（`opacity = 0.42`），避免走动或远离阴影视锥时产生悬浮感。
- **色调映射**：`ACESFilmicToneMapping`，`toneMappingExposure = 1.05`，`outputColorSpace = SRGBColorSpace`。
