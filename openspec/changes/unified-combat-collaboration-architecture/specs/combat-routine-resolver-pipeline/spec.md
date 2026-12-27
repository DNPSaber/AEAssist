## ADDED Requirements

### Requirement: 既有普通 Resolver 可附加有界候选能力
声明新契约的包 MAY 给已有普通 Gcd 或 Ogcd 注册键附加一次纯候选回调和一次受理通知。宿主 SHALL 在冻结前验证原 handler 仍存在，附加键唯一、回调齐全且 lane 正确。按原有声明顺序访问该键时 SHALL 只调用原 handler 或候选构建者之一，不新增第六种 Resolver 结果、不比较不同 Resolver 的候选，也不得跨越已有停止或 Plan 接管边界。

#### Scenario: 原键不可用
- **WHEN** 附加声明指向不存在的键、重复键、空委托或非普通 Gcd/Ogcd 声明
- **THEN** 原子拒绝候选发布，不产生可部分调用的注册

#### Scenario: 有候选和没有候选的区别
- **WHEN** 新能力启用，候选构建者没有给出动作
- **THEN** 按 `NoDecision` 继续，不再调用该键的原 handler；若给出非空合法列表而所有项均被环境预检排除，本帧结束新动作选择

#### Scenario: 内容非法或运行中抛错
- **WHEN** 候选列表超容量、局部 ID 重复、目录键无效或跨 lane
- **THEN** 拒绝整批并记录，不执行部分结果；构建中抛异常时丢弃已写部分，按原回调异常和设置故障规则处理

#### Scenario: 旧停止语义仍有效
- **WHEN** 先前的 resolver 已返回 `StopLane`、`StopForFrame` 或获接受的 `PlanRequest`
- **THEN** 属于被停止范围的候选回调不执行，也不通过附加能力重启扫描
