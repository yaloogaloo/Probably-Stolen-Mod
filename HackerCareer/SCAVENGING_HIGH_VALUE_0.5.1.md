# 义体拾荒修复与高价值物品审计

## 0.5.0 根因

Steam 正式安装、ModLoader 审计和开发 DLL 均为 0.5.0。DLL 的 SHA-256 为 `AAA60860EB2A0CBB0FA6E549381BBC01C8296954EDFF92C88792B7B75D17E3C0`，游戏程序集的 SHA-256 为 `725CB999D019DFF1FF31BED353C7F9BB8D81A7605A15DE1F80F5A3A6CF7B1D05`，与 Rev13 基线一致。

- 原版右键 Activate 调用 `GameItem.ActivateSlotItem`，其物品回调把唯一实例 ID 写入 `active_cyberware`。随身携带本身不会启用义肢。原版 Equip 是另一条动作。拾荒读取原生夜间背包和口袋图，要求随身有该选中实例、完好度大于零，并排除场景地面。同 ID 的物品类型判断使用原版物品标识，等级使用持久化的真实解禁率。将义肢留在店里、放到地面、选择了另一件或未启用时，都不会获得增益。
- 0.5.0 的开关只匹配低频。标准仍使用 ×1 防伤和原版次数，完美使用 ×0.5、+1，超限使用 ×0.75、+1。低频与完美只调高工具、一阶模组、二阶模组权重。在无地点事件时，完美主抽中的垃圾子表仍占约 62.83%，其中 `junk` 占该子表 85%，单件垃圾约占 53.41%。0.5.0 的超限扩展合法池还有普通矿石，并未为完美提供高价值池。
- `MapUIManager.UpdateScavUI` 和 `RollMinorWound/RollMajorWound` 共用 `ScavHelper.GetMinorWoundChance/GetMajorWoundChance`。前者格式化 getter 的返回值，后者直接把返回值传给 `RNG.Roll(float)`。Mod 的 Postfix 修改的是同一个返回值。显示的百分比是该阶段随机检查的参数。原版教程豁免、先轻伤后重伤、幸运避伤都能影响最终结局。报废轻伤单独判定，沿用真实解禁率的旧规则。9% 和 2% 与无其他修正、已搜四次的原版值一致。历史正式日志没有记录当次选中实例和地点事件，单凭数字无法判定是哪条无增益分支。

## 原版目录与候选

隔离 Rev13 实机在原版表加载后遍历 `DirectoryMaster` 的原版目录，得到 516 个直接注册 ID。另有 18 个预制入口。对材料、模组、工具、杂项等重点目录实际调用 `ItemSpawner.Spawn`，记录了 232 个实例。以下价值取原版实例生成后的 `unitValue`。能量电池另有原生按电量计算的估价，明确区分其字段。下列候选都不在垃圾场原版 54 条主抽记录中。磁带的降质附加掉落是独立机制。[原版目录原始记录](validation/runtime-catalog-0.5.1.log) · [原版垃圾场权重](SCAVENGING_POOL_REV13.csv)

### 纳入稀有池

每次成功搜索只检查一次稀有池，概率 35%。命中后替换原版主掉落。表内权重合计 100。以下概率以成功搜索为条件，并包含 35% 的入池概率。

- `rare_electronic`，Electronic Parts (Rare)，350，材料。原版残骸和商人渠道可见的稀有电子元件。权重 25，概率 8.75%。
- `advanced_flux_agent`，Flux Smelting Agent (Advanced)，300，材料。原版熔炉识别的高级耗材，原版稀有商人和工程箱会生成。权重 25，概率 8.75%。
- `system_module_streamlining`，Streamlining Module，125，通用机器模组。可重复获得、体积小，补齐偏实用的稀有档。权重 20，概率 7.00%。
- `module_extractor_advanced`，Module Extractor (Advanced)，350，工具。工程箱、发明家和稀有商人原生货源，可用于拆取模组。权重 12，概率 4.20%。
- `furnace_module_blast`，Furnace Module (Blast)，150，熔炉模组。原版设备组件，可重复安装和交易。权重 9，概率 3.15%。
- `xray_scanner`，Portable XRay Scanner，400，工具。原版识别和检查工具，生成实例为普通工具类别。权重 5，概率 1.75%。
- `printer_module_cnc`，Computer Numerical Control Module，400，打印机模组。原版枪匠可供货，打印机原生读取该 ID。权重 3，概率 1.05%。
- `hypertech_electronic`，Electronic Parts (Hypertech)，2500，材料。原版高级供货目录中的电子元件。其高价值对应权重 1，概率 0.35%。

### 排除候选

- `rare_ore`，Rare Metal Ore，30，材料。高价值池留给价值和用途更明确的材料。
- `current_converter`，Current Converter，300，工具。原版商人有货，同时参与剧情奖励并带 `IMPORTANT_TAG`，本轮排除。
- `sec_keycard`，Disposable Keycard (Security)，100，门禁卡，原版违禁等级 2。可影响区域访问。
- `business_permit`，Business Permit，0，文档。是经营许可。
- `scav_token`，Scavenger's Token，100，特殊物品。保留原版用途和取得机制。
- `cassette14`，Music Cassette - Junkyard Jockey (Pristine)，150，艺术品和奢侈品。保留原版收藏和磁带掉落机制。
- `mind_reprogrammer`，Mind Reprogrammer，5000，工具。排除高价值进度道具。
- `turbo_booster_hypertech`，Hypertech Turbo Booster，15000，工具。排除会显著抬高初期生产能力及交易收益的设备。
- `energy_credit_breeder`，Self Charging Energy Cell，原版 `unitBaseValue` 为 400，能量电池。排除可长期改变供电资源的设备。

## 0.5.1 接入

`AllGradesUsePerfectScavengingBonus` 默认开启。四个真实品级共用完美效果。例中无其他修正，原版上限 5→6，第一次轻伤 5%→2.5%、重伤 1%→0.5%，已搜四次时 9%→4.5%、2%→1%。超限正常磨损、直接报废、报废伤害继续用真实解禁率。关闭测试开关时，低频只防伤，标准有 20% 的稀有池机会，完美 35%，超限先判 3% 原版违禁扩展池、余下再判 45% 高价值池。当前统一测试模式的实际超限也用完美池。

主掉落命中稀有池后仍由 `SpawnFromLootTable → ItemSpawner` 生成，并经过 `ScavHelper.ScavengeDumpingGrounds → RunStats.OnScavengedItems → GraphUtils.TryAcceptAll` 放入原版场景拾取区。原版工具、地点事件触发的第二次抽取保留，跳过第二次义体稀有池检查。原版池保留 54 条记录与基础权重，只在有效义体的本次搜索中临时调整工具、一阶、二阶子表权重 ×1.5、×2.2、×3.5。无有效义体时所有原版概率、次数和 RNG 调用均原样保留。每次已消费的搜索记录选中实例、真实及生效品级、原版→最终概率和上限、主掉落池及掉落 ID。

如果原版伤势、厄运等前置条件未通过，任何物品池都不会被抽取。因此单次点击得到某个稀有奖励的概率等于该次进入原版掉落分支的概率，再乘以上述该奖励的成功搜索条件概率。无地点事件时，统一完美下主抽出普通 `junk` 的概率约 34.71%，原版额外抽取可以额外产出垃圾。
