# 月球观测数据来源

本课程项目使用 [NASA Scientific Visualization Studio 的 CGI Moon Kit](https://svs.gsfc.nasa.gov/4720/)。可视化作者为 Ernie Wright。月面颜色来自 LRO Camera 团队的广角相机拼接观测，测高来自 Lunar Orbiter Laser Altimeter 团队。

**Credit to NASA’s Scientific Visualization Studio**  
Lunar Reconnaissance Orbiter (LRO), LROC / Arizona State University and LOLA science teams.

| 原始文件 | 用途 | SHA-256 |
|---|---|---|
| [lroc_color_2k.jpg](https://svs.gsfc.nasa.gov/vis/a000000/a004700/a004720/lroc_color_2k.jpg) | 2048 × 1024，sRGB 反照率 | f7130a1822681fa7512d7dcfd40db8c10b9ba4f06777910348698260ed7a2170 |
| [ldem_4_uint.tif](https://svs.gsfc.nasa.gov/vis/a000000/a004700/a004720/ldem_4_uint.tif) | 每度 4 个样点，16 位无符号，0.5 米每单位，零高程为 20000 | e6668bec27fc9b8fbb02d198c7ddfb08eedeeb790167b494f95e6b34201da05e |

项目保留原始文件，Unity 按平台导入。两图均为中央经度 0° 的等距圆柱投影。月相、光照和观察方向由教学场景计算。太阳、伴飞星和气辉是实时模拟。请遵循 [NASA 媒体使用指南](https://www.nasa.gov/nasa-brand-center/images-and-media/)。本项目独立开发，仅用于教学展示，无 NASA 背书。
