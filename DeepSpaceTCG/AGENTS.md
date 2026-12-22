每次修改 Deep Space TCG 均须递增版本号，同步更新 DeepSpaceTCG.csproj、manifest.xml、README.md 和发布包 releases/DeepSpaceTCG-{version}.zip。不得覆盖同版本发布包。启动日志与扫描报告写入 logs/，不要放在项目根目录。

## 原版业务语义与资产交互永久开发原则（STAGE-TOURNAMENT-07）

1. **物品定义统一**：NPC 与玩家使用的同类物品（如 `deep_space_tcg.deck_box`）必须共享同一物品定义、储藏类型（`TypeHelper.STORAGE`）、贴图、网格尺寸、容器规格与基础交互，严禁为展示或防盗创建独立伪造物品定义或虚拟镜像。
2. **所有权与权限分离**：资产归属（`GeneralHelper.SetItemOwned` / `IS_OWNED_TAG`）、物品操作权限（`mayInventoryAddItemFunc` / `mayInventoryRemoveItemFunc` / `GameItem.MayRemove`）与只读查看权限（`GeneralHelper.MayInteractNonOwnedActivate`、卡面放大预览）必须严格解耦；未拥有物品可开放只读查看，但绝不可因此修改真实所有权、创建可交易副本或进入玩家资产树。
3. **API 语义一致性**：调用原版 API 前必须核实其底层语义与副作用（含 Tooltip 与事件链），优先复用原版非拥有容器与物品权限机制，仅在原生机制不足时做最小权限扩展。
4. **禁止伪造业务状态**：严禁使用机器运行锁（如 `GameInventory.LockInv()` / `LOCKED_WORKING_TAG`）、虚假所有权、临时占位窗口或每帧强改坐标等手段掩盖权限控制或布局初始化缺陷；任何状态提示必须对应真实业务状态，不得仅隐藏或替换错误文案。
