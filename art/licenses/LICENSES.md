# 许可证与素材出处（Licenses）

1. **本项目自制 3D 模型、PBR 贴图与 HDR 环境图**
   - 文件：`assets/models/**/*.glb`、`assets/textures/**/*.png`、`assets/lighting/overcast-street.hdr`、`art-source/scripts/*.py`
   - 出处：本轮在项目内通过自研程序化脚本原创生成，无第三方受版权限制的模型或贴图导入。
   - 许可：随本项目分发（MIT 兼容）。

2. **Three.js 0.180.0 Loader 与工具模块**
   - 文件：`vendor/GLTFLoader.js`、`vendor/HDRLoader.js`、`vendor/RGBELoader.js`、`vendor/SkeletonUtils.js`、`vendor/BufferGeometryUtils.js`
   - 出处：Three.js 官方发布包 `three@0.180.0`（与现有 `vendor/three.module.js` 同版本，已将裸导入改写为本地 `./three.module.js`）。
   - 许可：MIT License（详见 `vendor/LICENSE`）。

3. **招牌纹理使用字体**
   - 字体：Noto Serif CJK Bold（思源宋体粗体），仅离线栅格化渲染到 `assets/textures/props/shop-signs_basecolor.png` 图集，未分发字体源文件。
   - 许可：SIL Open Font License 1.1（允许商用、修改与随产品分发栅格化结果）。
