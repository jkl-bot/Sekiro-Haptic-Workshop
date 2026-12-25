# 第三方组件与来源

## 发行包内的组件

**[me3 0.14.0](https://github.com/garyttierney/me3/releases/tag/v0.14.0)** 用于加载 Mod。Windows 发行包保留运行文件及上游提供的许可文本，位于 `SekiroWorkshop/runtime/me3-v0.14.0/`。

- `bin/me3.exe`
- `bin/me3-launcher.exe`
- `bin/me3_mod_host.dll`
- `LICENSE-MIT`
- `LICENSE-APACHE`

## 初次准备游戏文件

**[UXM Selective Unpack 2.4.2](https://github.com/Nordgaren/UXM-Selective-Unpack/releases/tag/2.4.2)** 由安装器在首次准备时从上游发行页获取，也可手动选择官方 ZIP。下载文件名是 `UXM.Selective.Unpack.2.4.2.0.zip`。安装器核对以下 SHA-256 后使用。

```text
F190D4C1C2CC545644D5755F2FD2035F2F0443C0CE51C92EB3777450BC006AB9
```

安装器使用玩家本机的 Steam 版《只狼》1.06。发行包不附带游戏、解包资源、存档或游戏自带的压缩库。

## 开发时参考的数据

攻击分类脚本 `src/classify.py` 记录了两个固定版本的数据来源。

- [sekiro-online/params](https://github.com/sekiro-online/params/tree/37ae0f3120721e7a8661dc676f3db136684f85f9/src)
- [soulsmods/Paramdex](https://github.com/soulsmods/Paramdex/tree/ff7245e524329bc3eab00036723d2bd53384cedf/SDT/Names)

这些项目及其许可归相应作者所有。相关游戏、设备和平台名称用于说明兼容性。本项目为独立社区作品。
