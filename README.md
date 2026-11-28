# 陪伴（RimCompanion）

> 给 RimWorld 1.6 的独立 AI 陪伴 Mod：把一个殖民者交给 AI，让她陪着你、听你说话，也真的会动手干活。

![RimCompanion icon](Textures/UI/CompanionIcon.png)

## 项目简介

**陪伴（RimCompanion）** 是一个不依赖 Python、外部服务或 DSH 会话的 RimWorld AI 陪伴 Mod。它把 OpenAI-compatible 大模型接口直接接入游戏，在 C# 内完成聊天、人格提示词、动作解析和游戏内执行。

你可以在当前地图里指定一个 **AI 小人** 和一个 **主角小人**。AI 小人会跟随并保护主角，根据主角的处境产生相应心情；你也可以打开透明聊天窗，直接和她说话、让她砍树、采集、治疗、救援或战斗。

## 功能

- **绑定与陪伴**：从当前地图的殖民者中选择 AI 小人与主角小人，建立专属陪伴关系。
- **游戏内聊天**：独立透明聊天窗口，支持 Enter / 小键盘 Enter 发送；不阻挡世界操作。
- **自然语言指令**：聊天内容可触发跟随、砍树、采集浆果、治疗、救援、攻击附近敌人等动作，并记录执行结果。
- **动态心情系统**：陪在主角身边 +5；主角开心 +3、低落 -4、饥饿 -4、疲劳 -3、受伤 -6、倒下 -10；离得太远 -2、主角离开 -20。
- **自动保护**：主角倒地时触发紧急救援检查，AI 小人会优先尝试救助。
- **AI 控制权**：默认由 AI 控制，可随时接管或交回 AI；被征召时会受到对应拦截。
- **自定义标记**：AI 小人头顶的标记文字与颜色可在设置页修改，工作时名字显示为蓝色。
- **可选 RimTalk 集成**：检测到 RimTalk / RimTalk TTS 时优先使用其气泡与语音；未安装时使用自带气泡和聊天页。
- **本地配置**：接口地址、密钥、模型名、人格提示词、陪伴程度和自动陪伴均可保存在本机 Mod 设置中。

## 环境要求

| 项目 | 要求 |
| --- | --- |
| 游戏版本 | RimWorld 1.6 |
| 前置 Mod | [Harmony](https://steamcommunity.com/sharedfiles/filedetails/?id=2009463077) |
| 模型接口 | OpenAI-compatible `/chat/completions` |
| 外部运行环境 | 不需要 Python、Node.js 或独立服务器 |

## 安装

1. 确保已安装并启用 **Harmony**。
2. 将 `RimCompanion` 文件夹放入 `RimWorld/Mods` 目录。
3. 启动游戏并载入存档。
4. 打开「选项 → Mod 设置 → 陪伴」，完成 AI 小人、主角、接口和人格配置。
5. 点击底部「陪伴」标签页，或使用「打开聊天窗口」开始对话。

详细图文步骤见 [安装说明.txt](安装说明.txt)。

## 配置说明

打开「选项 → Mod 设置 → 陪伴」：

1. **AI 控制的殖民者**：选择由 AI 控制的小人。
2. **主角殖民者**：选择你本人扮演的小人。
3. **接口地址**：填到 `/v1` 为止，例如 `https://api.deepseek.com/v1` 或本机 `http://127.0.0.1:3425/v1`。
4. **接口密钥**：填服务商生成的 API Key；本机网关通常可留空。
5. **模型名**：填接口实际可用的模型名，例如 `deepseek-chat`。
6. **人格提示词**：描述她是谁、怎么说话、和你的关系；支持 `{助手名}` / `{主角名}` 占位符。
7. **陪伴程度**：话少 / 正常 / 话多。
8. **自动陪伴**：开启后她会自主找事做并主动说话。

> 密钥只保存在本机 Mod 设置中，不会写入仓库或打包文件。聊天内容会发送到你配置的模型接口。

## 构建

项目使用 .NET Framework 4.7.1 与 RimWorld 1.6 的 Managed 程序集编译。

```powershell
# 在项目根目录执行
.\build.ps1 -GamePath "D:\SteamLibrary\steamapps\common\RimWorld"
```

或使用 Python 脚本：

```bash
python compile.py
```

输出文件：`1.6/Assemblies/RimCompanion.dll`。

## 目录结构

```text
RimCompanion/
├─ About/About.xml              # Mod 元数据
├─ Defs/                        # 心情与 UI 定义
├─ Source/                      # C# 源码
├─ 1.6/Assemblies/              # 编译后的 DLL
├─ Textures/UI/                 # 图标资源
├─ build.ps1                    # PowerShell 构建脚本
├─ compile.py                   # Python 构建脚本
├─ 安装说明.txt                 # 中文安装教程
└─ README.md
```

## 兼容性与说明

- 仅支持 RimWorld **1.6**。
- 必须加载 **Harmony**。
- RimTalk / RimTalk TTS 为可选增强；不同版本的方法签名可能需要适配。
- 这是个人项目，当前版本为 **0.2.0**，功能仍在持续完善中。

## 项目状态

- 版本：`0.2.0`
- 状态：开发中
- 仓库：私有
