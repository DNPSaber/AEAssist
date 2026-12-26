(() => {
  'use strict';

  const S = window.Studio = window.Studio || {};

  S.EVENT_KINDS = ['Raidwide', 'TankBuster', 'Bleed', 'MultiHit', 'Knockback', 'Stack', 'Spread', 'Enrage', 'Mechanic'];
  S.DAMAGE_TYPES = ['Unknown', 'Physical', 'Magical', 'Darkness'];
  S.SEVERITIES = ['Low', 'Medium', 'High', 'Lethal'];
  S.WINDOW_KINDS = ['untargetable', 'invulnerable', 'action-locked', 'player-dead'];
  S.TRIGGER_KINDS = [
    'time', 'hp-below', 'ability-cast', 'action-effect', 'actor-spawn', 'actor-despawn',
    'targetable-changed', 'voice-line', 'status-changed', 'headmarker', 'tether',
    'map-effect', 'director-update', 'action-timeline', 'variable', 'all', 'any'
  ];

  S.TIER_ORDER = ['ultimate', 'savage', 'extreme', 'custom'];

  S.ENUM_LABELS = {
    'zh-CN': {
      eventKind: {
        Raidwide: '全屏 AOE (Raidwide)', TankBuster: '死刑 (TankBuster)', Bleed: '流血 DoT (Bleed)',
        MultiHit: '多段伤害 (MultiHit)', Knockback: '击退 (Knockback)', Stack: '分摊 (Stack)',
        Spread: '分散 (Spread)', Enrage: '狂暴 (Enrage)', Mechanic: '机制 (Mechanic)'
      },
      damageType: { Magical: '魔法伤害 (Magical)', Physical: '物理伤害 (Physical)', Darkness: '特殊无属性 (Darkness)', Unknown: '未知 (Unknown)' },
      severity: { Low: '低 (Low)', Medium: '中 (Medium)', High: '高 (High)', Lethal: '致命 (Lethal)' },
      windowKind: { untargetable: 'Boss 不可选中 (untargetable)', invulnerable: 'Boss 无敌 (invulnerable)', 'action-locked': '角色动作锁定 (action-locked)', 'player-dead': '角色死亡 (player-dead)' },
      trigKind: {
        time: '阶段内时间 (time)', 'hp-below': '血量低于 % (hp-below)', 'ability-cast': '开始读条 (ability-cast)',
        'action-effect': '技能判定 (action-effect)', 'actor-spawn': '实体出现 (actor-spawn)', 'actor-despawn': '实体消失 (actor-despawn)',
        'targetable-changed': '可选中变化 (targetable-changed)', 'voice-line': '台词触发 (voice-line)',
        'status-changed': '状态变化 (status-changed)', headmarker: '点名图标 (headmarker)', tether: '连线触发 (tether)',
        'map-effect': '场地变化 (map-effect)', 'director-update': '导演事件 (director-update)', 'action-timeline': '动作动画 (action-timeline)',
        'weather-changed': '天气切换 (weather-changed)',
        variable: '变量匹配 (variable)', all: '全部满足 AND (all)', any: '任一满足 OR (any)'
      },
      burstMode: { forbidden: '延后爆发 / 停手留资源 (forbidden)', allowed: '允许爆发 (allowed)' },
      actionKind: {
        command: 'ACR 技能指令 (command)', mutation: '开关 / 策略变更 (mutation)', hotkey: '快捷键触发 (hotkey)', script: 'C# 脚本函数 (script)',
        UseCommand: 'ACR 技能指令', SetMutation: '策略开关', TriggerHotkey: '快捷键触发', HoldBurst: '延后爆发', Run: '条件回调 (Run)', Poll: '轮询回调 (Poll)', Custom: '自定义动作'
      },
      reactiveKind: {
        OnPhaseEnter: '进入阶段', AtPhaseTime: '阶段定时', OnStatusApplied: '状态施加', OnStatusRemoved: '状态移除',
        OnCountdown: '倒计时', OnPullInit: '开怪初始化', Countdown: '倒计时', PullInit: '开怪初始化', StatusRemoved: '状态移除',
        OnBossCast: 'Boss 读条', OnCombatEvent: '战斗事件', OnPhaseFrame: '阶段每帧', Reactive: '反应监听'
      },
      anchor: { Impact: '判定时刻', CastStart: '读条开始', Start: '开始时刻', End: '结束时刻' },
      findingSeverity: { error: '错误', warning: '警告', info: '提示' },
      tier: { ultimate: '绝境战 (Ultimate)', savage: '零式 (Savage)', extreme: '极神 / 幻巧 (Extreme)', custom: '自定义 / 其他' },
      repeat: { once: '仅触发一次 (once)', everyFrame: '每帧持续 (everyFrame)', cooldown: '按冷却重复 (cooldown)' },
      origin: { auto: '自动生成 (auto)', manual: '人工精修 (manual)' }
    },
    'en': {
      eventKind: {
        Raidwide: 'Raidwide AoE', TankBuster: 'Tank Buster', Bleed: 'Bleed DoT',
        MultiHit: 'Multi-Hit', Knockback: 'Knockback', Stack: 'Stack',
        Spread: 'Spread', Enrage: 'Enrage', Mechanic: 'Mechanic'
      },
      damageType: { Magical: 'Magical', Physical: 'Physical', Darkness: 'Darkness (Unmitigable)', Unknown: 'Unknown' },
      severity: { Low: 'Low', Medium: 'Medium', High: 'High', Lethal: 'Lethal' },
      windowKind: { untargetable: 'Boss Untargetable', invulnerable: 'Boss Invulnerable', 'action-locked': 'Player Action-Locked', 'player-dead': 'Player Dead' },
      trigKind: {
        time: 'Phase Elapsed (time)', 'hp-below': 'Boss HP Below % (hp-below)', 'ability-cast': 'Cast Start (ability-cast)',
        'action-effect': 'Action Effect (action-effect)', 'actor-spawn': 'Actor Spawn (actor-spawn)', 'actor-despawn': 'Actor Despawn (actor-despawn)',
        'targetable-changed': 'Targetable Changed', 'voice-line': 'Voice Line (voice-line)',
        'status-changed': 'Status Changed (status-changed)', headmarker: 'Headmarker (headmarker)', tether: 'Tether (tether)',
        'map-effect': 'Map Effect (map-effect)', 'director-update': 'Director Update (director-update)', 'action-timeline': 'Action Timeline (action-timeline)',
        'weather-changed': 'Weather Changed (weather-changed)',
        variable: 'Variable Match (variable)', all: 'All Conditions AND (all)', any: 'Any Condition OR (any)'
      },
      burstMode: { forbidden: 'Hold Burst (forbidden)', allowed: 'Allow Burst (allowed)' },
      actionKind: {
        command: 'ACR Command (command)', mutation: 'Setting / Strategy (mutation)', hotkey: 'Hotkey (hotkey)', script: 'C# Script Entry (script)',
        UseCommand: 'ACR Command', SetMutation: 'Setting Mutation', TriggerHotkey: 'Hotkey', HoldBurst: 'Hold Burst', Run: 'Conditional Handler (Run)', Poll: 'Polling Handler (Poll)', Custom: 'Custom Action'
      },
      reactiveKind: {
        OnPhaseEnter: 'Phase Enter', AtPhaseTime: 'Phase Time', OnStatusApplied: 'Status Applied', OnStatusRemoved: 'Status Removed',
        OnCountdown: 'Countdown', OnPullInit: 'Pull Init', Countdown: 'Countdown', PullInit: 'Pull Init', StatusRemoved: 'Status Removed',
        OnBossCast: 'Boss Cast', OnCombatEvent: 'Combat Event', OnPhaseFrame: 'Phase Frame', Reactive: 'Reactive'
      },
      anchor: { Impact: 'Impact', CastStart: 'Cast Start', Start: 'Start', End: 'End' },
      findingSeverity: { error: 'Error', warning: 'Warning', info: 'Info' },
      tier: { ultimate: 'Ultimate', savage: 'Savage', extreme: 'Extreme', custom: 'Custom / Other' },
      repeat: { once: 'Trigger Once (once)', everyFrame: 'Every Frame (everyFrame)', cooldown: 'On Cooldown (cooldown)' },
      origin: { auto: 'Auto-Generated (auto)', manual: 'Manual Override (manual)' }
    },
    'ja': {
      eventKind: {
        Raidwide: '全体攻撃 (Raidwide)', TankBuster: '強攻撃 / タンクバスター (TankBuster)', Bleed: '継続ダメージ DoT (Bleed)',
        MultiHit: '連続攻撃 (MultiHit)', Knockback: 'ノックバック (Knockback)', Stack: '頭割り (Stack)',
        Spread: '散開 (Spread)', Enrage: '時間切れ (Enrage)', Mechanic: 'ギミック (Mechanic)'
      },
      damageType: { Magical: '魔法 (Magical)', Physical: '物理 (Physical)', Darkness: '特殊 / 無属性 (Darkness)', Unknown: '不明 (Unknown)' },
      severity: { Low: '低 (Low)', Medium: '中 (Medium)', High: '高 (High)', Lethal: '致死 (Lethal)' },
      windowKind: { untargetable: 'ボス選択不可 (untargetable)', invulnerable: 'ボス無敵 (invulnerable)', 'action-locked': 'アクション硬直 (action-locked)', 'player-dead': '戦闘不能 (player-dead)' },
      trigKind: {
        time: 'フェーズ経過時間 (time)', 'hp-below': 'HP低下 % (hp-below)', 'ability-cast': '詠唱開始 (ability-cast)',
        'action-effect': '着弾判定 (action-effect)', 'actor-spawn': 'エンティティ出現 (actor-spawn)', 'actor-despawn': 'エンティティ消滅 (actor-despawn)',
        'targetable-changed': 'ターゲット可否変化', 'voice-line': 'セリフ (voice-line)',
        'status-changed': 'ステータス変化 (status-changed)', headmarker: 'マーカー (headmarker)', tether: '線 (tether)',
        'map-effect': 'マップ変化 (map-effect)', 'director-update': '演出イベント (director-update)', 'action-timeline': 'モーション (action-timeline)',
        'weather-changed': '天候変化 (weather-changed)',
        variable: '変数一致 (variable)', all: 'すべて満たす AND (all)', any: 'いずれか満たす OR (any)'
      },
      burstMode: { forbidden: 'バースト温存 (forbidden)', allowed: 'バースト許可 (allowed)' },
      actionKind: {
        command: 'ACR スキル指令 (command)', mutation: '設定切替 (mutation)', hotkey: 'ホットキー (hotkey)', script: 'C# スクリプト (script)',
        UseCommand: 'ACR スキル指令', SetMutation: '設定トグル', TriggerHotkey: 'ホットキー', HoldBurst: 'バースト温存', Run: '条件ハンドラ (Run)', Poll: '監視ハンドラ (Poll)', Custom: 'カスタム'
      },
      reactiveKind: {
        OnPhaseEnter: 'フェーズ突入', AtPhaseTime: 'フェーズ時刻', OnStatusApplied: 'ステータス付与', OnStatusRemoved: 'ステータス解除',
        OnCountdown: 'カウントダウン', OnPullInit: '開幕初期化', Countdown: 'カウントダウン', PullInit: '開幕初期化', StatusRemoved: 'ステータス解除',
        OnBossCast: 'ボス詠唱', OnCombatEvent: '戦闘イベント', OnPhaseFrame: '毎フレーム', Reactive: 'リアクティブ'
      },
      anchor: { Impact: '着弾', CastStart: '詠唱開始', Start: '開始', End: '終了' },
      findingSeverity: { error: 'エラー', warning: '警告', info: '情報' },
      tier: { ultimate: '絶 (Ultimate)', savage: '零式 (Savage)', extreme: '極 (Extreme)', custom: 'カスタム / その他' },
      repeat: { once: '1回のみ (once)', everyFrame: '毎フレーム (everyFrame)', cooldown: 'リキャスト毎 (cooldown)' },
      origin: { auto: '自動生成 (auto)', manual: '手動調整 (manual)' }
    }
  };

  S.SKILL_CATALOG = {
    'mit.party.troubadour': { 'zh-CN': '行吟', 'en': 'Troubadour', 'ja': 'トルバドゥール', canonicalFor: 'Troubadour' },
    'Troubadour': { aliasOf: 'mit.party.troubadour' },
    'troubadour': { aliasOf: 'mit.party.troubadour' },
    'mit.party.natures_minne': { 'zh-CN': '大地神的抒情恋歌', 'en': "Nature's Minne", 'ja': '地神のミンネ', canonicalFor: 'NaturesMinne' },
    'NaturesMinne': { aliasOf: 'mit.party.natures_minne' },
    'natures-minne': { aliasOf: 'mit.party.natures_minne' },
    'util.cleanse.wardens_paean': { 'zh-CN': '光阴神的礼赞凯歌 (驱散)', 'en': "The Warden's Paean (Cleanse)", 'ja': '時神のピーアン (エスナ)', canonicalFor: 'WardensPaean' },
    'WardensPaean': { aliasOf: 'util.cleanse.wardens_paean' },
    'wardens-paean': { aliasOf: 'util.cleanse.wardens_paean' },

    'arms-length': { 'zh-CN': '亲疏自行 (防击退)', 'en': "Arm's Length (Anti-KB)", 'ja': 'アームズレングス (ノックバック無効)' },
    'surecast': { 'zh-CN': '沉稳咏唱 (防击退)', 'en': 'Surecast (Anti-KB)', 'ja': '堅実魔 (ノックバック無効)' },
    'ArmsLength': { aliasOf: 'arms-length' },
    'Surecast': { aliasOf: 'surecast' },

    'mit.party.tactician': { 'zh-CN': '策动', 'en': 'Tactician', 'ja': 'タクティシャン', canonicalFor: 'Tactician' },
    'Tactician': { aliasOf: 'mit.party.tactician' },
    'tactician': { aliasOf: 'mit.party.tactician' },
    'mit.party.dismantle': { 'zh-CN': '武装解除', 'en': 'Dismantle', 'ja': 'ウェポンブレイク', canonicalFor: 'Dismantle' },
    'Dismantle': { aliasOf: 'mit.party.dismantle' },
    'dismantle': { aliasOf: 'mit.party.dismantle' },

    'mit.party.reprisal': { 'zh-CN': '雪仇', 'en': 'Reprisal', 'ja': 'リプライザル', canonicalFor: 'Reprisal' },
    'Reprisal': { aliasOf: 'mit.party.reprisal' },
    'reprisal': { aliasOf: 'mit.party.reprisal' },
    'mit.party.shake_it_off': { 'zh-CN': '摆脱', 'en': 'Shake It Off', 'ja': 'シェイクオフ', canonicalFor: 'ShakeItOff' },
    'ShakeItOff': { aliasOf: 'mit.party.shake_it_off' },
    'shake-it-off': { aliasOf: 'mit.party.shake_it_off' },
    'mit.self.bloodwhetting': { 'zh-CN': '原初的血气', 'en': 'Bloodwhetting', 'ja': '原初の血気', canonicalFor: 'Bloodwhetting' },
    'Bloodwhetting': { aliasOf: 'mit.self.bloodwhetting' },
    'raw-intuition': { aliasOf: 'mit.self.bloodwhetting' },
    'mit.self.rampart': { 'zh-CN': '铁壁', 'en': 'Rampart', 'ja': 'ランパート', canonicalFor: 'Rampart' },
    'Rampart': { aliasOf: 'mit.self.rampart' },
    'rampart': { aliasOf: 'mit.self.rampart' },
    'mit.self.vengeance': { 'zh-CN': '复仇 / 戮罪', 'en': 'Vengeance / Damnation', 'ja': 'ヴェンジェンス / ダムネーション', canonicalFor: 'Vengeance' },
    'Vengeance': { aliasOf: 'mit.self.vengeance' },
    'vengeance': { aliasOf: 'mit.self.vengeance' },
    'mit.self.thrill': { 'zh-CN': '战栗', 'en': 'Thrill of Battle', 'ja': 'スリル・オブ・バトル', canonicalFor: 'ThrillOfBattle' },
    'ThrillOfBattle': { aliasOf: 'mit.self.thrill' },
    'thrill-of-battle': { aliasOf: 'mit.self.thrill' },
    'mit.self.holmgang': { 'zh-CN': '死斗 (无敌)', 'en': 'Holmgang (Invuln)', 'ja': 'ホルムギャング (無敵)', canonicalFor: 'Holmgang' },
    'Holmgang': { aliasOf: 'mit.self.holmgang' },
    'holmgang': { aliasOf: 'mit.self.holmgang' },
    'mit.ally.nascent_flash': { 'zh-CN': '原初的勇猛 (队友)', 'en': 'Nascent Flash (Ally)', 'ja': '原初の猛り (味方)', canonicalFor: 'NascentFlash' },
    'NascentFlash': { aliasOf: 'mit.ally.nascent_flash' },
    'nascent-flash': { aliasOf: 'mit.ally.nascent_flash' },
    'ShirkOtherTank': { 'zh-CN': '退避 (另一坦克)', 'en': 'Shirk (Other Tank)', 'ja': 'シャーク (他タンク)' },
    'shirk-other-tank': { aliasOf: 'ShirkOtherTank' },
    'util.provoke': { 'zh-CN': '挑衅', 'en': 'Provoke', 'ja': '挑発' },

    'mit.party.temperance': { 'zh-CN': '节制', 'en': 'Temperance', 'ja': 'テンペランス', canonicalFor: 'Temperance' },
    'Temperance': { aliasOf: 'mit.party.temperance' },
    'temperance': { aliasOf: 'mit.party.temperance' },
    'mit.party.liturgy': { 'zh-CN': '礼仪之铃', 'en': 'Liturgy of the Bell', 'ja': 'リタージー・オブ・ベル', canonicalFor: 'LiturgyOfTheBell' },
    'LiturgyOfTheBell': { aliasOf: 'mit.party.liturgy' },
    'liturgy-of-the-bell': { aliasOf: 'mit.party.liturgy' },
    'mit.party.plenary': { 'zh-CN': '全大赦', 'en': 'Plenary Indulgence', 'ja': 'インドゥルゲンティア', canonicalFor: 'PlenaryIndulgence' },
    'PlenaryIndulgence': { aliasOf: 'mit.party.plenary' },
    'plenary-indulgence': { aliasOf: 'mit.party.plenary' },
    'mit.ally.aquaveil': { 'zh-CN': '水流幕 (单体减伤)', 'en': 'Aquaveil (Ally)', 'ja': 'アクアヴェール (単体軽減)', canonicalFor: 'Aquaveil' },
    'Aquaveil': { aliasOf: 'mit.ally.aquaveil' },
    'aquaveil': { aliasOf: 'mit.ally.aquaveil' },
    'mit.ally.benison': { 'zh-CN': '神祝祷 (单体盾)', 'en': 'Divine Benison (Ally)', 'ja': 'ディヴァインベニゾン (バリア)', canonicalFor: 'DivineBenison' },
    'DivineBenison': { aliasOf: 'mit.ally.benison' },
    'divine-benison': { aliasOf: 'mit.ally.benison' },

    'mit.self.tempera_coat': { 'zh-CN': '坦培拉涂层', 'en': 'Tempera Coat', 'ja': 'テンペラコート' },
    'tempera-coat': { aliasOf: 'mit.self.tempera_coat' },
    'mit.party.tempera_grassa': { 'zh-CN': '坦培拉涂彩 (团盾)', 'en': 'Tempera Grassa', 'ja': 'テンペラグラッサ' },
    'tempera-grassa': { aliasOf: 'mit.party.tempera_grassa' },
    'mit.party.addle': { 'zh-CN': '昏乱', 'en': 'Addle', 'ja': 'アドル' },
    'addle': { aliasOf: 'mit.party.addle' },
    'mit.party.feint': { 'zh-CN': '牵制', 'en': 'Feint', 'ja': '牽制' },
    'feint': { aliasOf: 'mit.party.feint' },
    'mit.party.shield_samba': { 'zh-CN': '防守之桑巴', 'en': 'Shield Samba', 'ja': '守りのサンバ' },
    'mit.party.heart_of_light': { 'zh-CN': '光之心', 'en': 'Heart of Light', 'ja': 'ハート・オブ・ライト' },
    'mit.party.dark_missionary': { 'zh-CN': '暗黑布道', 'en': 'Dark Missionary', 'ja': 'ダークミッショナリー' },
    'mit.party.divine_veil': { 'zh-CN': '圣光幕帘', 'en': 'Divine Veil', 'ja': 'ディヴァインヴェール' },
    'mit.party.passage_of_arms': { 'zh-CN': '武装戍卫', 'en': 'Passage of Arms', 'ja': 'パッセージ・オブ・アームズ' },
    'mit.party.kerachole': { 'zh-CN': '坚角清汁', 'en': 'Kerachole', 'ja': 'ケーラコレ' },
    'mit.party.sacred_soil': { 'zh-CN': '野战治疗阵', 'en': 'Sacred Soil', 'ja': '野戦治療の陣' },

    'SuppressBurst': { 'zh-CN': '抑制自动爆发', 'en': 'Suppress Burst', 'ja': 'バースト抑制' },
    'SuppressDot': { 'zh-CN': '暂停自动 DoT', 'en': 'Suppress DoT', 'ja': 'DoT 一時停止' },

    'burst.off': { 'zh-CN': '关闭自动爆发 (留资源)', 'en': 'Disable Auto Burst (Hold)', 'ja': '自動バースト停止 (温存)' },
    'burst.on': { 'zh-CN': '恢复自动爆发', 'en': 'Enable Auto Burst', 'ja': '自動バースト許可' },
    'dots.off': { 'zh-CN': '停用自动 DoT', 'en': 'Disable Auto DoT', 'ja': '自動 DoT 停止' },
    'dots.on': { 'zh-CN': '开启自动 DoT', 'en': 'Enable Auto DoT', 'ja': '自動 DoT 許可' },
    'ban.clear': { 'zh-CN': '清空全部禁用开关', 'en': 'Clear All Restrictions', 'ja': '全禁止フラグ解除' },

    'ai.burst.off': { 'zh-CN': '快捷键：关闭爆发', 'en': 'Hotkey: Burst Off', 'ja': 'HK: バースト停止' },
    'ai.burst.on': { 'zh-CN': '快捷键：开启爆发', 'en': 'Hotkey: Burst On', 'ja': 'HK: バースト許可' },
    'ai.burst.suppress': { 'zh-CN': '快捷键：临时抑制爆发', 'en': 'Hotkey: Suppress Burst', 'ja': 'HK: バースト抑制' },
    'ai.dot.off': { 'zh-CN': '快捷键：停用 DoT', 'en': 'Hotkey: DoT Off', 'ja': 'HK: DoT 停止' },
    'ai.dot.on': { 'zh-CN': '快捷键：开启 DoT', 'en': 'Hotkey: DoT On', 'ja': 'HK: DoT 許可' },
    'ai.dot.suppress': { 'zh-CN': '快捷键：临时停用 DoT', 'en': 'Hotkey: Suppress DoT', 'ja': 'HK: DoT 抑制' }
  };

  S.HELP_TOPICS = {
    'zh-CN': {
      mode: ['编辑模式切换', '「合并编辑」同时展示并保存副本轴与职业爆发/减伤/规则；「仅副本轴」专注调整 Boss 机制、停手和转场，无需加载或修改任何职业轴。'],
      filePicker: ['切换副本轴与职业轴', '点击选择已发现的 .encounter.json / .job.json 文件或手动输入路径加载；选定副本轴后，职业轴列表会自动过滤仅保留该副本的职业轴；橙点表示当前有未保存修改。'],
      undo: ['撤销 (Ctrl+Z)', '回退上一步副本轴节点、阶段或脚本元数据修改。'],
      reparse: ['重新解析 C# 脚本 (Ctrl+Enter)', '使用固定 Roslyn 分析器立即重新编译并提取监听投影与源码高亮，无需改动或依赖 AI。'],
      reloadScripts: ['从磁盘重载并解析', '放弃内存中的未保存脚本改动，重新从磁盘读取 .job.json 与 scripts/*.cs 并刷新投影。'],
      validate: ['离线多级校验（快速 / 完整）', '顶栏按钮默认执行「快速校验 (L1–L5)」，运行 L1–L4 与 L5 主正常轨迹以加速日常反馈；可在「⋯」菜单或「校验报告」页随时运行「完整多路径校验 (L1–L5)」。仅副本轴模式运行 L1–L2。'],
      save: ['保存并自动重载解析 (Ctrl+S)', '原地覆写磁盘文件（自动生成 .bak 备份），并立即从磁盘重载脚本、重新解析监听投影与更新甘特图/明细表。'],
      deploy: ['保存 vs 部署到本体', '「保存」覆盖当前正在编辑的磁盘文件（自动生成 .bak 备份）；「部署」会将副本轴与职业轴规范归档到游戏配置 Timelines/ 目录供插件直接加载。'],
      moreMenu: ['更多操作与快捷键', '包含完整多路径校验、原始 JSON 编辑器、encounterHash 自动同步选项与快捷键速查表。'],
      validateFull: ['完整多路径校验 (L1–L5)', '遍历全部杀速预设与乱序分支轨迹，执行完整的 L1–L5 回归检验。'],
      rawJson: ['原始 JSON 编辑器', '查看或手工编辑底层 .encounter.json / .job.json 清单内容并应用回工作区。'],
      lang: ['界面语言切换', '切换中文 / English / 日本語 界面与技能本地化显示。'],
      addPhase: ['新增阶段 (+ Phase)', '向副本轴 phaseGraph 追加一个新的阶段节点，并自动切换为该阶段视图。'],
      editPhase: ['编辑当前阶段属性', '在右侧属性面板查看或修改当前活跃阶段的 ID、显示名、重入标志或初始阶段设置。'],
      zoom: ['时间轴缩放', '调节甘特图每秒像素密度（4–36 px/s），方便查看细节或全局概览。'],
      zoomFit: ['适应视口宽度', '自动计算缩放比例使当前阶段或整场路径刚好铺满可用甘特图宽度。'],
      toggleDrawer: ['展开 / 收起底部工作区', '折叠或展开明细表、校验报告与 C# 脚本编辑器区域。'],
      addScript: ['新增 C# 脚本', '在 scripts/ 下生成一个新的 ITimelineJobScript 阶段监听模板文件并加入清单。'],
      removeScript: ['移除当前脚本', '从 .job.json 清单与工作区移除当前选中的 C# 脚本文件。'],
      lockNode: ['锁定 / 解锁节点', '切换选定节点的锁定状态（C# 脚本监听由源码控制，此处为只读）。'],
      deleteNode: ['删除选中节点', '从当前副本轴删除选中的事件、停手窗口、转场条件、阶段或脚本（Del）。'],
      deselectNode: ['取消选中', '清除当前选中项，回到当前阶段概览卡片。'],
      trackAdd: ['快速新增节点', '在当前阶段末尾新增一条同类事件、停手窗口或转场条件（也可直接在轨道空白处双击定位添加）。'],
      randomPool: ['乱序随机阶段池（互转机制）', '带有 🎲 标记的阶段属于同一个随机轮盘池，实战中出场顺序随机互换但总阶段集合固定。完整路径预览会将整池完整展开，并支持切换不同出现顺序。'],
      poolOrder: ['随机阶段出现顺序预设', '切换该随机阶段池在当前路线预览中的展开顺序（如 风→火→土 或 火→风→土），用于观察不同乱序下的技能时机与冷却跨度。'],
      autoSyncHash: ['副本指纹 encounterHash', '职业轴通过 encounterHash 绑定对应副本轴。开启后，编辑了副本机制再校验或保存时会自动重算并更新职业轴中的指纹，避免报不匹配错误。'],
      viewScope: ['单阶段视图 vs 整场路径预览', '「单阶段视图」只编辑当前 Phase（从 00:00 开始）；「整场路径预览」按有向无环顺序拼接一条完整路线，遇到随机阶段池时会将全部池内阶段完整展开并可切换出场顺序。'],
      phaseFlow: ['阶段入口与跳转条件', '展示如何进入当前阶段（入口 ←）以及会通过什么条件跳转到后续阶段（出口 →）。点击跳转胶囊可修改触发条件，点 ↗ 可直接切去目标阶段。'],
      trackWin: ['停手 / 状态窗口', '描述 Boss 无法攻击、无敌或玩家受限的时段。职业轴会据此自动避开空转或延后爆发。'],
      trackEv: ['Boss 伤害与机制', '副本的核心伤害或判定事件。支持拖拽或双击添加；底色深浅按严重度区分，左半白底宽度对应读条时长。'],
      trackTr: ['阶段跳转条件', '当满足时间、Boss 血量阈值或特定读条时切换到目标阶段。仅副本轴模式下会在轨道上展示时间点。'],
      trackBurst: ['爆发控制窗口（脚本只读投影）', '由 C# 脚本 AllowBurstWindow / HoldBurstWindow 声明。点击条块可联动定位并高亮脚本源码行。'],
      trackMit: ['机制监听与减伤（脚本只读投影）', '由 C# 脚本 OnMechanic(...) 声明。下方紫色虚线表示技能冷却（CD）覆盖；带 ⚡ 标记表示包含条件/轮询分支。点击可直接跳转到脚本源码行。'],
      trackRule: ['反应式监听（脚本只读投影）', '由 C# 脚本 OnPhaseEnter / AtPhaseTime / OnStatusApplied / OnBossCast / OnCombatEvent / OnPhaseFrame 声明。点击可直接跳转到脚本源码行。'],
      tableAction: ['明细表快捷操作', '点击任意行即可联动定位甘特图、属性面板与脚本源码；在 Boss 事件行可复制 OnMechanic(...) C# 脚本片段到剪贴板。'],
      offsetMs: ['局部时机 (s)', '相对于当前 Phase 进入时刻（00:00.00）的秒数偏移（支持两位小数，保存时换算为 ms），不随前一阶段快慢而变化。'],
      leadMs: ['提前量 (s)', '减伤相对于 Boss 判定或读条时间点提前多少秒施放（支持两位小数）。触发时机 = 事件时机 - 提前量。'],
      locked: ['锁定 (locked)', '勾选后标记为人工锁定保护项：后续重新生成或覆盖职业轴时，系统会保留该节点的时机与技能配置。'],
      origin: ['来源标记 (origin)', 'auto 表示工具自动推导，manual 表示经人工修改。拖动或改值后会自动标为 manual。'],
      actionKind: ['动作类型', '决定节点触发时调用 ACR 的哪类能力：ACR 技能指令（减伤/功能）、策略开关（如停手/关 DoT）、快捷键或 C# 脚本函数。'],
      targetKey: ['选择技能 / 动作', '直接从预置的职业减伤、防击退或策略清单中点选（自动按当前界面语言显示技能名，保存时写入规范指令键）。仅需扩展未录入的自定义指令时再选「自定义键名…」。'],
      repeat: ['重复策略 (repeat)', 'once 在条件成立时仅触发一次；everyFrame 条件成立期间每帧生效；cooldown 按冷却间隔周期触发。'],
      trigKind: ['触发类型 (trigger)', '决定何时从当前 Phase 转入目标 Phase，例如阶段耗时、Boss 血量百分比、特定技能读条，或 AND/OR 组合条件。'],
      priority: ['跳转优先级 (priority)', '同一 Phase 内若存在多条可能同时满足的跳转边，数值越高的跳转优先触发。'],
      impactMs: ['判定偏移 (s)', '从 Boss 开始读条到伤害实际生效结算的秒数延迟（支持两位小数），通常等于读条时长。'],
      skippable: ['可跳过 (skippable)', '勾选表示快打/高输出团队可能在 Boss 放完此技能前就已压进下一阶段，用于辅助校验提示。'],
      reentrant: ['可重入 (reentrant)', '勾选表示战斗流程允许多次回到并重新进入该 Phase（如循环阶段），进入次数和时间会重新计数。'],
      globalStart: ['全局参考起始 (s)', '为了通过结构区间顺序校验而记录的参考绝对起始秒数，通常由所属 Phase 起点 + 局部时机自动计算。'],
      linkedEvent: ['关联 Boss 事件', '此减伤所应对的副本伤害事件，切换关联事件会自动更新对应的阶段和事件时机。']
    },
    'en': {
      mode: ['Edit Mode', 'Combined edits both Encounter and Job timelines together; Encounter mode isolates boss mechanics, downtime, and phase transitions without requiring a job timeline.'],
      filePicker: ['Select Encounter & Job Files', 'Pick discovered .encounter.json / .job.json files or enter paths directly. Selecting an encounter automatically filters the job list to matching job timelines. An amber dot indicates unsaved changes.'],
      undo: ['Undo (Ctrl+Z)', 'Revert the previous edit to encounter nodes, phases, or script metadata.'],
      reparse: ['Re-parse C# Scripts (Ctrl+Enter)', 'Compile scripts deterministically with Roslyn and refresh read-only Gantt projections and source spans immediately.'],
      reloadScripts: ['Reload Scripts from Disk', 'Discard unsaved in-memory script edits and reload .job.json and scripts/*.cs from disk.'],
      validate: ['Offline Validation (Fast / Full)', 'Header Validate defaults to Fast Validation (L1–L4 + L5 Normal trajectory) for quick feedback. Run Full Multi-Path Validation from "⋯" or the Validation tab. Encounter mode runs L1–L2.'],
      save: ['Save & Auto-Reload (Ctrl+S)', 'Write changes in place (creating .bak backups), automatically reload scripts from disk, re-parse projections, and refresh the Gantt & table.'],
      deploy: ['Save vs Deploy', 'Save overwrites the current file on disk (creating a .bak backup). Deploy installs timelines cleanly into the plugin Timelines/ folder for live use.'],
      moreMenu: ['More Actions & Shortcuts', 'Access Full Multi-Path Validation, Raw JSON Editor, encounterHash sync option, and keyboard shortcuts.'],
      validateFull: ['Full Multi-Path Validation (L1–L5)', 'Run all kill-speed presets and branch trajectories through the full L1–L5 pipeline.'],
      rawJson: ['Raw JSON Editor', 'Inspect or directly edit the underlying .encounter.json / .job.json manifests and apply changes.'],
      lang: ['Interface Language', 'Switch UI and localized skill labels between 中文 / English / 日本語.'],
      addPhase: ['Add Phase (+ Phase)', 'Append a new phase node to the encounter phaseGraph and switch to it.'],
      editPhase: ['Edit Current Phase', 'Open phase ID, display name, initial-phase, and reentrant settings in the Inspector.'],
      zoom: ['Timeline Zoom', 'Adjust horizontal pixels per second (4–36 px/s) to inspect details or overview the fight.'],
      zoomFit: ['Fit to Viewport', 'Automatically scale the Gantt zoom so the active view fits the viewport width.'],
      toggleDrawer: ['Collapse / Expand Drawer', 'Toggle the bottom Timeline Table, Validation Report, and C# Scripts pane.'],
      addScript: ['New C# Script', 'Create a starter ITimelineJobScript file under scripts/ and register it in .job.json.'],
      removeScript: ['Remove Script', 'Remove the active C# script from the .job.json manifest and workspace.'],
      lockNode: ['Lock / Unlock Node', 'Toggle manual lock protection on the selected node (C# watch items are source-controlled).'],
      deleteNode: ['Delete Selected (Del)', 'Remove the selected event, window, transition, phase, or script.'],
      deselectNode: ['Clear Selection', 'Return the Inspector to the active phase summary overview.'],
      trackAdd: ['Quick Add Node', 'Append a new node at the end of the current phase, or double-click empty track space at any timestamp.'],
      randomPool: ['Random / Unordered Phase Pool', 'Phases marked with 🎲 belong to a mutually-connected random roulette pool. Path preview expands the whole pool and lets you switch order permutations.'],
      poolOrder: ['Random Pool Order Preset', 'Switch the display permutation order (e.g., Wind → Fire → Earth) for this random phase pool in Full Path Preview.'],
      autoSyncHash: ['Encounter Fingerprint Sync', 'Job timelines bind to a specific encounter schedule via encounterHash. Keeping this enabled auto-updates encounterHash on the job file whenever you edit the encounter.'],
      viewScope: ['Single Phase vs Path Preview', 'Single Phase edits one phase cleanly from 00:00. Full Path Preview selects a DAG route, fully expanding random phase pools so all members and orderings stay visible.'],
      phaseFlow: ['Phase Flow Strip', 'Shows incoming parent phases (From ←) and outgoing transitions (To →). Click any transition chip to edit triggers or ↗ to jump straight to that phase.'],
      trackWin: ['Downtime / State Windows', 'Marks periods where the boss is untargetable/invulnerable or players are locked. Job burst/mitigation checks factor these gaps in automatically.'],
      trackEv: ['Boss Mechanics', 'Encounter damage or mechanic events. Drag horizontally or double-click empty space to add; shading shows cast duration.'],
      trackTr: ['Phase Transitions', 'Rules that advance from this phase to the next (time elapsed, Boss HP%, or ability cast).'],
      trackBurst: ['Burst Control Windows (Read-Only Projection)', 'Projected from C# AllowBurstWindow / HoldBurstWindow calls. Click any bar to highlight its source span in the Scripts editor.'],
      trackMit: ['Mechanic Watches & Mitigation (Read-Only Projection)', 'Projected from C# OnMechanic(...) calls. Dashed underlines show cooldown coverage; ⚡ badges denote conditional Run/Poll handlers.'],
      trackRule: ['Reactive Watches (Read-Only Projection)', 'Projected from C# OnPhaseEnter / AtPhaseTime / OnStatusApplied / OnBossCast / OnCombatEvent / OnPhaseFrame calls. Click to jump to source code.'],
      tableAction: ['Table Quick Actions', 'Click any row to focus in Gantt, Inspector, and C# Scripts. On Boss rows in Combined mode, click the snippet button to copy an OnMechanic(...) template.'],
      offsetMs: ['Local Offset (s)', 'Seconds elapsed since entering the current Phase (00:00.00), independent of kill speed in prior phases (up to 2 decimals; stored as ms).'],
      leadMs: ['Lead Time (s)', 'How many seconds BEFORE the boss event this mitigation fires (Trigger = Event Offset - Lead, up to 2 decimals).'],
      locked: ['Locked Override', 'Marks this entry as protected so future regenerations or updates preserve your manual timing and action choice.'],
      origin: ['Origin', 'Indicates whether an entry was auto-generated or manually adjusted in the editor.'],
      actionKind: ['Action Kind', 'Selects which ACR capability to invoke: Command, Setting Mutation, Hotkey, or a custom C# script entry.'],
      targetKey: ['Skill / Action Selection', 'Pick from localized predefined mitigations, anti-knockbacks, mutations, or hotkeys without memorizing internal IDs. Choose "Custom key..." only for unlisted entries.'],
      repeat: ['Repeat Policy', 'once fires a single time when satisfied; everyFrame applies continuously while true; cooldown repeats at cooldown intervals.'],
      trigKind: ['Transition Trigger', 'Condition that moves the encounter to the target phase (phase time, Boss HP%, cast start, or composite AND/OR).'],
      priority: ['Priority', 'When multiple transitions can fire in the same phase, higher priority wins first.'],
      impactMs: ['Impact Offset (s)', 'Delay from cast start to damage resolution in seconds (up to 2 decimals; normally equals Cast Time).'],
      skippable: ['Skippable', 'Marks mechanics that high-DPS parties may skip by pushing HP below the phase threshold early.'],
      reentrant: ['Reentrant Phase', 'Allows the phase graph to re-enter this phase multiple times in a fight (e.g. looping final phase).'],
      globalStart: ['Global Start (s)', 'Nominal timeline timestamp in seconds used for L1 interval ordering; normally synced from phase nominal start + local offset.'],
      linkedEvent: ['Linked Boss Event', 'The Boss event this mitigation responds to. Changing it updates phase and base offset automatically.']
    },
    'ja': {
      mode: ['編集モード', '「統合編集」ではコンテンツ軸とジョブ軸を同時に編集し、「コンテンツ軸のみ」ではボスギミックとフェーズ遷移のみに集中できます。'],
      filePicker: ['ファイル選択 (.encounter / .job)', '検出済みのタイムラインを選択するかパスを指定して読み込みます。コンテンツ軸を選ぶと、ジョブ軸一覧は該当コンテンツのものだけに自動絞り込みされます。オレンジ色の点は未保存の変更を示します。'],
      undo: ['元に戻す (Ctrl+Z)', '直前のノード・フェーズ・スクリプトメタデータの変更を取り消します。'],
      reparse: ['C# スクリプト再解析 (Ctrl+Enter)', 'Roslyn でスクリプトを決定論的に再コンパイルし、投影ガントチャートとソース位置を即時更新します。'],
      reloadScripts: ['ディスクから再読込', '未保存の編集を破棄し、ディスク上の .job.json と scripts/*.cs を再読み込みして解析します。'],
      validate: ['オフライン検証（高速 / 完全）', '上部ボタンは「高速検証 (L1–L5)」（L1–L4＋L5通常ルートのみ）を即時実行します。「⋯」または検証タブから「完全マルチパス検証 (L1–L5)」も実行可能です。コンテンツ軸のみでは L1–L2 を実行します。'],
      save: ['保存＆自動再読込解析 (Ctrl+S)', 'ディスクへ保存（.bak 作成）した直後に自動でスクリプトを再読み込み・再解析し、ガントチャートを更新します。'],
      deploy: ['保存 vs 配備', '「保存」は現在のファイルを上書き保存（.bak バックアップ作成）し、「配備」はプラグインの Timelines/ フォルダへ正式配置します。'],
      moreMenu: ['詳細メニュー＆ショートカット', '完全マルチパス検証、生 JSON エディタ、encounterHash 自動同期、ショートカット一覧を開きます。'],
      validateFull: ['完全マルチパス検証 (L1–L5)', 'すべての討伐速度と分岐パスに対して L1–L5 の完全検証を実行します。'],
      rawJson: ['生 JSON エディタ', '.encounter.json / .job.json マニフェストを直接編集して反映します。'],
      lang: ['表示言語切替', 'UI とスキル名の表示言語を 中文 / English / 日本語 から切り替えます。'],
      addPhase: ['フェーズ追加 (+ Phase)', 'phaseGraph に新しいフェーズを追加して切り替えます。'],
      editPhase: ['フェーズ属性編集', '現在のフェーズ ID、表示名、初期フェーズ、再突入設定をインスペクタで編集します。'],
      zoom: ['タイムライン拡大率', 'ガントチャートの横軸スケール（4–36 px/s）を調整します。'],
      zoomFit: ['画面幅に合わせる', '現在の表示ルートがビューポート幅に収まるよう自動調整します。'],
      toggleDrawer: ['下部パネル開閉', '明細・検証レポート・C# スクリプト領域を開閉します。'],
      addScript: ['新規 C# スクリプト', 'scripts/ に ITimelineJobScript テンプレートを新規作成して登録します。'],
      removeScript: ['スクリプト削除', '選択中の C# スクリプトをマニフェストから除外します。'],
      lockNode: ['ロック切替', '選択ノードのロックを切り替えます（C# スクリプト投影は読取専用）。'],
      deleteNode: ['選択項目を削除 (Del)', '選択中のイベント・ウィンドウ・遷移・フェーズ・スクリプトを削除します。'],
      deselectNode: ['選択解除', 'フェーズ概要カードに戻ります。'],
      trackAdd: ['ノード追加', '現在のフェーズ末尾にノードを追加します（空き領域のダブルクリックでも位置指定追加が可能）。'],
      randomPool: ['ランダム抽選フェーズプール', '🎲 が付いたフェーズは順番がランダムに入れ替わる共有プールです。パスプレビューでは全メンバーを展開し、出現順を切り替えて確認できます。'],
      poolOrder: ['ランダムプール順プリセット', '全体パスプレビュー上でこのランダムプールの展開順序（例: 風→火→土）を切り替えます。'],
      autoSyncHash: ['encounterHash 自動同期', 'コンテンツ軸を変更して検証・保存する際、ジョブ軸の encounterHash を自動再計算して不整合エラーを防ぎます。'],
      viewScope: ['単一フェーズ vs パスプレビュー', '単一フェーズは 00:00 から個別に編集します。全体パスプレビューはランダムプールを全展開しつつ排他分岐を分離表示します。'],
      phaseFlow: ['フェーズ入口と遷移条件', 'このフェーズへの入口（←）と次のフェーズへの遷移（→）を表示します。クリックで編集、↗ で遷移先へ移動します。'],
      trackWin: ['履行 / 状態ウィンドウ', 'ボスが選択不可・無敵となる時間帯。バースト制御や軽減計算に自動反映されます。'],
      trackEv: ['ボスギミック', 'ボスからの攻撃・ギミックイベント。ドラッグ移動やダブルクリック追加に対応し、薄枠が詠唱時間を示します。'],
      trackTr: ['フェーズ遷移条件', '時間経過・HP低下・特定詠唱などで次フェーズへ移行する条件です。'],
      trackBurst: ['バースト制御（スクリプト読取専用投影）', 'C# スクリプトの AllowBurstWindow / HoldBurstWindow から投影されます。クリックで該当スクリプト行へ移動します。'],
      trackMit: ['ギミック監視・軽減（スクリプト読取専用投影）', 'C# スクリプトの OnMechanic(...) から投影されます。破線はリキャスト範囲、⚡ は条件付き Run/Poll ハンドラを示します。'],
      trackRule: ['リアクティブ監視（スクリプト読取専用投影）', 'C# スクリプトの OnPhaseEnter / AtPhaseTime / OnStatusApplied / OnBossCast / OnCombatEvent / OnPhaseFrame から投影されます。'],
      tableAction: ['明細テーブル操作', '行クリックでガント・インスペクタ・C# スクリプトが連動します。ボス行では OnMechanic(...) の C# スニペットをコピーできます。'],
      offsetMs: ['ローカル時刻 (s)', '現在のフェーズ突入（00:00.00）からの経過秒数です（小数第2位まで対応、保存時は ms 換算）。'],
      leadMs: ['先行入力 (s)', 'ギミック判定より何秒早く軽減を使うか（小数第2位まで対応、発動時刻 = イベント時刻 - 先行量）。'],
      locked: ['ロック (locked)', '手動確定済みとして保護し、将来の再生成時にこの設定が上書きされないようにします。'],
      origin: ['由来 (origin)', 'auto は自動生成、manual は手動調整済みであることを示します。'],
      actionKind: ['アクション種別', 'ACR コマンド、設定変更 (mutation)、ホットキー、C# スクリプトのどれを実行するか選びます。'],
      targetKey: ['スキル / アクション選択', '事前登録された軽減・ノックバック無効・設定一覧から多言語表示名で選択できます。リストにない拡張用キーのみ「カスタムキー…」を使用してください。'],
      repeat: ['反復設定 (repeat)', 'once は条件成立時に1度だけ実行、everyFrame は成立中毎フレーム適用、cooldown はリキャスト毎です。'],
      trigKind: ['遷移トリガー', '次フェーズへ切り替える条件（経過時間、HP%、詠唱開始、AND/OR 複合など）を設定します。'],
      priority: ['優先度 (priority)', '同時成立する遷移が複数ある場合、数値が大きい遷移が優先されます。'],
      impactMs: ['着弾判定 (s)', '詠唱開始から実際のダメージ判定までの遅延秒数です（小数第2位まで対応、通常は詠唱時間と同じ）。'],
      skippable: ['スキップ可 (skippable)', '高火力パーティでフェーズ移行によりスキップされ得るギミックであることを示します。'],
      reentrant: ['再突入可 (reentrant)', 'ループフェーズなど、同じフェーズに複数回突入することを許可します。'],
      globalStart: ['全体基準時刻 (s)', 'L1 区間順序チェック用の基準絶対秒数です。通常はフェーズ基準時刻 + ローカル時刻で自動計算されます。'],
      linkedEvent: ['対象ボスイベント', 'この軽減が紐づくギミックを選択します。変更するとフェーズと基準時刻も自動更新されます。']
    }
  };

  S.I18N = {
    'zh-CN': {
      'file.encounter': '副本轴 (.encounter.json)',
      'file.job': '职业轴 (.job.json)',
      'file.encounterPh': '或输入 .encounter.json 路径',
      'file.jobPh': '或输入 .job.json 路径',
      'file.selectEnc': '-- 选择副本轴 --',
      'file.selectJob': '-- 选择职业轴 --',
      'file.encounterOnlyOpt': '-- 仅副本轴（不加载职业轴） --',
      'file.noMatchingJobs': '（当前副本暂无匹配的职业轴）',
      'file.unloaded': '未加载时间轴',
      'file.encOnlyTag': '仅副本',
      'mode.combined': '合并编辑',
      'mode.encounter': '仅副本轴',
      'btn.load': '加载',
      'btn.validateFast': '快速校验 (L1–L5)',
      'btn.validateFull': '完整多路径校验 (L1–L5)',
      'btn.validateEnc': '校验 (L1–L2)',
      'btn.save': '保存',
      'btn.deploy': '部署',
      'btn.rawJson': '原始 JSON 编辑器',
      'btn.addPhase': '+ 阶段',
      'btn.editPhase': '✎ 阶段',
      'btn.fit': '适应',
      'btn.addScript': '+ 新增脚本',
      'btn.delScript': '移除',
      'btn.reparse': '重新解析脚本 (Ctrl+Enter)',
      'btn.reparseTop': '重新解析',
      'btn.reloadParse': '从磁盘重载并解析',
      'btn.reloadTop': '重载脚本',
      'btn.copySnippet': '复制 C# 片段',
      'btn.apply': '应用',
      'btn.close': '关闭',
      'opt.autoSyncHash': '自动同步 encounterHash',
      'help.shortcuts': '快捷键与操作',
      'help.undo': '撤销上一步',
      'help.save': '保存并自动重载解析',
      'help.reparse': '重新解析 C# 脚本',
      'help.nudge': '微调选中节点 ±0.1s (Shift ±1s)',
      'help.del': '删除选中节点',
      'help.dbl': '在轨道空白处直接新增',
      'view.single': '单阶段视图',
      'view.pathPrefix': '整场路径: ',
      'flow.in': '入口 ←',
      'flow.out': '出口 →',
      'flow.initial': '初始阶段',
      'flow.unreachable': '(无入口 — 不可达)',
      'flow.local': '阶段时长:',
      'flow.addTrans': '+ 跳转',
      'flow.pathBanner': '线性路径预览（随机池展开）:',
      'flow.pathHint': '点击阶段块或上方标签返回单阶段编辑',
      'pool.badge': '🎲 随机阶段池',
      'pool.orderLabel': '🎲 顺序:',
      'pool.intraTag': '池内',
      'pool.exitTag': '出池',
      'track.phaseHeader': 'Phase 分段',
      'track.rulerPath': '整场路径时间轴',
      'track.rulerPhase': '阶段: ',
      'track.winTitle': '停手 / 状态窗口',
      'track.winSub': 'Boss 不可选中 / 无敌',
      'track.evTitle': 'Boss 伤害与机制',
      'track.evSub': '机制 / 死刑 / AOE',
      'track.trTitle': '阶段跳转条件',
      'track.trSub': '转场触发器',
      'track.burstTitle': '爆发控制',
      'track.burstSub': '延后 / 开启爆发',
      'track.mitTitle': '机制监听与减伤',
      'track.mitSub': 'OnMechanic + CD 覆盖',
      'track.ruleTitle': '反应式监听',
      'track.ruleSub': 'Phase / Status / Cast / Event',
      'track.scriptsLbl': '挂载脚本:',
      'burst.hold': '延后爆发',
      'burst.allow': '开启爆发',
      'tab.table': '时间轴明细表',
      'tab.report': '校验报告',
      'tab.scripts': 'C# 脚本',
      'table.all': '全部',
      'table.catEvent': 'Boss 机制',
      'table.catWindow': '停手窗口',
      'table.catBurst': '爆发控制',
      'table.catMit': '机制监听',
      'table.catRule': '反应监听',
      'table.searchPh': '搜索名称、技能、函数或文件...',
      'table.time': '时间',
      'table.cat': '类别',
      'table.name': '名称 / 动作',
      'table.params': '关键参数',
      'table.state': '源码位置',
      'table.actions': '操作',
      'table.lead': '提前',
      'table.addMit': '📋 C# 片段',
      'table.jumpCode': '↗ 代码',
      'table.empty': '当前阶段暂无匹配条目，可在甘特图空白处双击或点左侧「+」新增。',
      'action.groupRecommended': '推荐减伤与防击退',
      'action.groupOther': '其他可用指令',
      'action.groupMutations': '策略开关',
      'action.groupHotkeys': '快捷键',
      'action.groupScripts': 'C# 脚本入口',
      'action.customOpt': '自定义键名…',
      'action.customPh': '输入自定义技能键 / 入口',
      'scope.party': '团减/团队',
      'scope.self': '自身',
      'scope.ally': '队友',
      'insp.title': '属性',
      'insp.none': '未选中',
      'insp.summaryTitle': '当前阶段概览',
      'insp.events': 'Boss 事件',
      'insp.windows': '停手窗口',
      'insp.transitions': '跳转分支',
      'insp.mits': '减伤规划',
      'insp.tipsTitle': '快捷交互',
      'insp.tip1': '点击下方明细表或甘特图条块即可联动定位',
      'insp.tip2': '方向键 ← / → 微调 ±0.1s（Shift ±1s）',
      'insp.tip3': '悬停任意按钮或字段名可查看功能说明，双击轨道空白处即时新增',
      'insp.advanced': '高级字段',
      'insp.id': '标识符 (ID)',
      'insp.name': '显示名称',
      'insp.offsetMs': '局部时机 (s)',
      'insp.durationMs': '持续时长 (s)',
      'insp.castMs': '读条时长 (s)',
      'insp.impactMs': '伤害判定 (s)',
      'insp.actionId': '技能 Action ID',
      'insp.kind': '机制类别',
      'insp.damageType': '伤害属性',
      'insp.severity': '威胁程度',
      'insp.skippable': '高输出可跳过',
      'insp.tags': '标签 (逗号分隔)',
      'insp.phase': '所属阶段',
      'insp.windowType': '窗口类型',
      'insp.targetId': '目标对象 ID',
      'insp.startMs': '开始时间 (s)',
      'insp.endMs': '结束时间 (s)',
      'insp.fromPhase': '源阶段',
      'insp.targetPhase': '目标阶段',
      'insp.priority': '跳转优先级',
      'insp.trigKind': '触发条件类型',
      'insp.jumpToTarget': '切往目标阶段 ↗',
      'insp.reentrant': '允许重复进入该阶段',
      'insp.initialBtn': '设为初始阶段',
      'insp.alreadyInitial': '已是初始阶段',
      'insp.encLen': '副本总长上限 (s)',
      'insp.burstLocal': '阶段内时机 (s)',
      'insp.globalStart': '全局参考起始 (s)',
      'insp.mode': '爆发模式',
      'insp.locked': '人工锁定（防止重生成覆盖）',
      'insp.origin': '编辑来源',
      'insp.linkedEvent': '关联 Boss 事件',
      'insp.mitTrigLocal': '实际触发时机 (s)',
      'insp.leadMs': '提前量 (s)',
      'insp.actionKind': '动作类型',
      'insp.targetKey': '技能 / 动作',
      'insp.repeat': '重复策略',
      'insp.scriptPath': '脚本路径',
      'insp.hpPct': '血量阈值 (%)',
      'insp.nameId': 'NPC Name ID',
      'insp.targetableChk': '目标变为可选中 (true)',
      'insp.voiceTxt': '台词文本',
      'insp.varName': '变量名',
      'insp.varVal': '变量值',
      'insp.roBanner': '只读 C# 脚本投影：如需调整时机、技能或条件，请直接编辑下方 C# 脚本并点击「重新解析脚本」。',
      'insp.sourceLoc': '声明源码位置',
      'insp.handlerSpan': '回调方法源码',
      'insp.triggerSummary': '触发摘要',
      'insp.anchor': '锚点 (Anchor)',
      'insp.directCmd': '直接指令',
      'insp.confirmKey': '确认动作 (Confirm)',
      'insp.extractedCmds': '静态提取指令',
      'insp.extractedMuts': '静态提取策略开关',
      'insp.extractedHotkeys': '静态提取快捷键',
      'insp.cooldown': '冷却时长',
      'insp.note': '备注 (Note)',
      'insp.uncoveredTitle': '当前阶段未覆盖的高危机制',
      'col.level': '层级',
      'col.severity': '级别',
      'col.code': '代码',
      'col.message': '信息',
      'col.location': '位置',
      'report.notRun': '未校验',
      'report.emptyHint': '点击顶栏「快速校验」执行常规预览，或点右侧按钮运行完整多路径校验。',
      'report.passBadge': '通过 · {0} 错误',
      'report.failBadge': '失败 · {0} 错误',
      'script.hint': '保存（Ctrl+S）后自动重载并重新解析',
      'raw.title': '原始 JSON',
      'toast.connected': 'Studio 已就绪',
      'toast.loaded': '时间轴已加载',
      'toast.encOnlyLoaded': '已切换为仅加载副本轴',
      'toast.validating': '正在执行校验...',
      'toast.saving': '正在保存...',
      'toast.deploying': '正在部署到 AEAssist4...',
      'toast.saved': '已保存 {0} 个文件（备份 {1} 个）',
      'toast.savedAndParsed': '已保存 {0} 个文件并自动重载解析完成',
      'toast.deployed': '已部署 {0} 个文件（备份 {1} 个）',
      'toast.undone': '已撤销上一步修改',
      'toast.deleted': '已删除选中节点',
      'toast.added': '已新增节点',
      'toast.noJob': '当前未加载职业轴，已保持「仅副本轴」模式',
      'toast.jsonErr': 'JSON 语法错误: ',
      'toast.jsonApplied': '已应用 JSON 修改',
      'toast.reparsedOk': '脚本解析完成（无错误）',
      'toast.reparsedErr': '脚本解析存在 {0} 个错误',
      'toast.reloadedOk': '已从磁盘重载脚本并完成解析',
      'toast.copiedSnippet': '已复制 OnMechanic C# 片段到剪贴板',
      'confirm.managedRepoOverwrite': '此文件属于远端托管时间轴仓库「{0}」，后续更新该仓库时会覆盖原位修改（旧版本会备份到 .backups/）。建议改用「部署」保存到 local 仓库。\n\n确定仍要原位覆盖吗？',
      'busy.init': '正在初始化 Studio 工作区…',
      'busy.initHint': '正在扫描时间轴并解析已加载的脚本…',
      'busy.loadingJob': '正在加载职业轴并编译 C# 脚本…',
      'busy.loadingJobHint': '首次编译 Roslyn 与解析能力清单可能需要 1–5 秒，请稍候…',
      'busy.loadingEnc': '正在加载副本轴…',
      'busy.loadingEncHint': '正在读取副本阶段与机制数据…',
      'busy.clearingJob': '正在切换为仅副本轴…',
      'busy.reparsing': '正在编译并解析 C# 脚本…',
      'busy.reloading': '正在从磁盘重载并解析脚本…',
      'busy.saving': '正在保存…',
      'busy.savingAndParsing': '正在保存并自动重载解析…',
      'busy.deploying': '正在部署到 AEAssist4…',
      'busy.validatingFast': '正在执行快速校验 (L1–L5)…',
      'busy.validatingFull': '正在执行完整多路径校验 (L1–L5)…',
      'busy.validatingEnc': '正在执行副本轴校验 (L1–L2)…',
      'brand.title': '时间轴编辑器',
      'page.title': 'AEAssist4 时间轴编辑器',
      'aria.language': '界面语言',
      'file.loading': '正在加载…',
      'unit.pxPerSec': '{0} px/s',
      'unit.cd': '冷却 {0}',
      'unit.win': '窗口 {0}',
      'unit.phaseBound': '限本阶段',
      'label.global': '全局',
      'label.watch': '监听',
      'label.handler': '回调',
      'label.newMechanic': '新机制',
      'label.defaultVoiceText': '转场台词',
      'label.actionIdPrefix': '技能ID:{0}',
      'label.mutation': '策略开关',
      'label.hotkey': '快捷键',
      'label.holdBurst': '延后爆发',
      'label.langZh': '中',
      'label.langEn': 'EN',
      'insp.metadataTitle': '时间轴元数据',
      'insp.encTitle': '副本标题',
      'insp.jobTitle': '职业轴标题',
      'insp.targets': '目标列表 (Targets)',
      'insp.targetDataId': 'Data ID: {0}',
      'insp.namePhZh': '中文名称',
      'insp.namePhEn': '英文名称 (English)',
      'report.pass': '通过',
      'report.fail': '失败',
      'report.summaryPass': '校验通过（{0} 错误，{1} 警告）',
      'report.summaryFail': '校验失败（{0} 错误，{1} 警告）',
      'metric.durationMs': '总时长(ms)',
      'metric.dps': '秒伤',
      'metric.baselineDps': '基准秒伤',
      'metric.dpsRatio': '输出比',
      'metric.gcdUptime': 'GCD利用率',
      'metric.mitigationsFired': '已触发减伤',
      'metric.mitigationsExpected': '预期减伤',
      'metric.trajectories': '仿真轨迹数',
      'metric.avgFrameMs': '平均帧耗(ms)',
      'metric.maxFrameMs': '峰值帧耗(ms)',
      'metric.phasesVisited': '覆盖阶段数',
      'trig.unknown': '未知',
      'trig.hpBelow': '血量<{0}%',
      'trig.castStart': '读条 {0}',
      'trig.castFinish': '读条完 {0}',
      'trig.actionEffect': '判定 {0}',
      'trig.actorSpawn': '出现 {0}',
      'trig.actorDespawn': '消失 {0}',
      'trig.actorDespawnAll': '全消失 {0}',
      'trig.targetableOn': '可选中',
      'trig.targetableOff': '不可选中',
      'trig.voiceYell': '台词 #{0}',
      'trig.statusGain': '状态+{0}',
      'trig.statusLose': '状态-{0}',
      'trig.headmarker': '点名 #{0}',
      'trig.tether': '连线 #{0}',
      'trig.mapEffect': '场地[{0}]={1}',
      'trig.directorUpdate': '导演 #{0}',
      'trig.actionTimeline': '动画 #{0}',
      'trig.trigger': '触发器',
      'react.onPhaseEnter': '进入阶段 {0}',
      'react.atPhaseTime': '阶段 {0} @ {1}',
      'react.onStatusApplied': '状态 #{0}{1}',
      'react.onStatusRemoved': '状态移除 #{0}{1}',
      'react.onCountdown': '倒计时 -{0}',
      'react.onPullInit': '开怪前导初始化',
      'react.onStatusStacks': ' ≥{0}层',
      'react.onBossCast': 'Boss 读条 {0}',
      'react.onCombatEvent': '战斗事件 {0}',
      'react.onPhaseFrame': '阶段 {0} 每帧'
    },
    'en': {
      'file.encounter': 'Encounter (.encounter.json)',
      'file.job': 'Job (.job.json)',
      'file.encounterPh': 'Or enter .encounter.json path',
      'file.jobPh': 'Or enter .job.json path',
      'file.selectEnc': '-- Select Encounter --',
      'file.selectJob': '-- Select Job --',
      'file.encounterOnlyOpt': '-- Encounter Only (No Job) --',
      'file.noMatchingJobs': '(No job timelines for this encounter)',
      'file.unloaded': 'No timeline loaded',
      'file.encOnlyTag': 'Encounter only',
      'mode.combined': 'Combined',
      'mode.encounter': 'Encounter',
      'btn.load': 'Load',
      'btn.validateFast': 'Fast Validate (L1–L5)',
      'btn.validateFull': 'Full Multi-Path (L1–L5)',
      'btn.validateEnc': 'Validate (L1–L2)',
      'btn.save': 'Save',
      'btn.deploy': 'Deploy',
      'btn.rawJson': 'Raw JSON Editor',
      'btn.addPhase': '+ Phase',
      'btn.editPhase': '✎ Phase',
      'btn.fit': 'Fit',
      'btn.addScript': '+ New Script',
      'btn.delScript': 'Remove',
      'btn.reparse': 'Re-parse Scripts (Ctrl+Enter)',
      'btn.reparseTop': 'Re-parse',
      'btn.reloadParse': 'Reload from Disk & Re-parse',
      'btn.reloadTop': 'Reload',
      'btn.copySnippet': 'Copy C# Snippet',
      'btn.apply': 'Apply',
      'btn.close': 'Close',
      'opt.autoSyncHash': 'Auto-sync encounterHash',
      'help.shortcuts': 'Shortcuts',
      'help.undo': 'Undo',
      'help.save': 'Save & auto-reload',
      'help.reparse': 'Re-parse C# scripts',
      'help.nudge': 'Nudge selected ±0.1s (Shift ±1s)',
      'help.del': 'Delete selected',
      'help.dbl': 'Double-click empty lane to add node',
      'view.single': 'Single Phase',
      'view.pathPrefix': 'Path: ',
      'flow.in': 'From ←',
      'flow.out': 'To →',
      'flow.initial': 'Initial Phase',
      'flow.unreachable': '(Unreachable)',
      'flow.local': 'Duration:',
      'flow.addTrans': '+ Transition',
      'flow.pathBanner': 'Linear Path Preview (random pools expanded):',
      'flow.pathHint': 'Click any phase block or tab to return to single-phase edit',
      'pool.badge': '🎲 Random Pool',
      'pool.orderLabel': '🎲 Order:',
      'pool.intraTag': 'intra',
      'pool.exitTag': 'exit',
      'track.phaseHeader': 'Phases',
      'track.rulerPath': 'Full Path Timeline',
      'track.rulerPhase': 'Phase: ',
      'track.winTitle': 'Downtime / State',
      'track.winSub': 'Untargetable / Invuln',
      'track.evTitle': 'Boss Mechanics',
      'track.evSub': 'AoE / Buster / Mech',
      'track.trTitle': 'Transitions',
      'track.trSub': 'Phase Triggers',
      'track.burstTitle': 'Burst Control',
      'track.burstSub': 'Hold / Allow Burst',
      'track.mitTitle': 'Mechanic Watches',
      'track.mitSub': 'OnMechanic + CD',
      'track.ruleTitle': 'Reactive Watches',
      'track.ruleSub': 'Phase / Status / Cast / Event',
      'track.scriptsLbl': 'Attached Scripts:',
      'burst.hold': 'Hold Burst',
      'burst.allow': 'Burst',
      'tab.table': 'Timeline Table',
      'tab.report': 'Validation',
      'tab.scripts': 'C# Scripts',
      'table.all': 'All',
      'table.catEvent': 'Boss',
      'table.catWindow': 'Downtime',
      'table.catBurst': 'Burst',
      'table.catMit': 'Mechanic',
      'table.catRule': 'Reactive',
      'table.searchPh': 'Filter by name, command, handler, or file...',
      'table.time': 'Time',
      'table.cat': 'Type',
      'table.name': 'Name / Action',
      'table.params': 'Parameters',
      'table.state': 'Source',
      'table.actions': 'Actions',
      'table.lead': 'lead',
      'table.addMit': '📋 C#',
      'table.jumpCode': '↗ Code',
      'table.empty': 'No entries match the current filter. Double-click a track or click "+" to add one.',
      'action.groupRecommended': 'Mitigation & Anti-Knockback',
      'action.groupOther': 'Other Commands',
      'action.groupMutations': 'Setting Mutations',
      'action.groupHotkeys': 'Hotkeys',
      'action.groupScripts': 'C# Script Entries',
      'action.customOpt': 'Custom key...',
      'action.customPh': 'Enter custom command / entry key',
      'scope.party': 'party',
      'scope.self': 'self',
      'scope.ally': 'ally',
      'insp.title': 'Inspector',
      'insp.none': 'None',
      'insp.summaryTitle': 'Phase Summary',
      'insp.events': 'Boss Events',
      'insp.windows': 'Downtime Windows',
      'insp.transitions': 'Transitions',
      'insp.mits': 'Mitigations',
      'insp.tipsTitle': 'Quick Tips',
      'insp.tip1': 'Click rows in the Timeline Table or bars in the Gantt to sync',
      'insp.tip2': 'Use ← / → arrows to nudge ±0.1s (Shift ±1s)',
      'insp.tip3': 'Click "+" or double-click empty track to add; hover any control or label for tips',
      'insp.advanced': 'Advanced Fields',
      'insp.id': 'ID',
      'insp.name': 'Name',
      'insp.offsetMs': 'Local Offset (s)',
      'insp.durationMs': 'Duration (s)',
      'insp.castMs': 'Cast Time (s)',
      'insp.impactMs': 'Impact Offset (s)',
      'insp.actionId': 'Action ID',
      'insp.kind': 'Mechanic Kind',
      'insp.damageType': 'Damage Type',
      'insp.severity': 'Severity',
      'insp.skippable': 'Skippable (high DPS)',
      'insp.tags': 'Tags (comma-sep)',
      'insp.phase': 'Phase',
      'insp.windowType': 'Window Type',
      'insp.targetId': 'Target ID',
      'insp.startMs': 'Start (s)',
      'insp.endMs': 'End (s)',
      'insp.fromPhase': 'From Phase',
      'insp.targetPhase': 'Target Phase',
      'insp.priority': 'Priority',
      'insp.trigKind': 'Trigger Kind',
      'insp.jumpToTarget': 'Jump to target phase ↗',
      'insp.reentrant': 'Reentrant Phase',
      'insp.initialBtn': 'Set as Initial Phase',
      'insp.alreadyInitial': 'Initial Phase',
      'insp.encLen': 'Total Length Cap (s)',
      'insp.burstLocal': 'Phase Offset (s)',
      'insp.globalStart': 'Global Start (s)',
      'insp.mode': 'Burst Mode',
      'insp.locked': 'Locked (protect from overwrite)',
      'insp.origin': 'Origin',
      'insp.linkedEvent': 'Linked Event',
      'insp.mitTrigLocal': 'Trigger Offset (s)',
      'insp.leadMs': 'Lead Time (s)',
      'insp.actionKind': 'Action Kind',
      'insp.targetKey': 'Skill / Action',
      'insp.repeat': 'Repeat Policy',
      'insp.scriptPath': 'Script Path',
      'insp.hpPct': 'HP Threshold (%)',
      'insp.nameId': 'NPC Name ID',
      'insp.targetableChk': 'Becomes Targetable (true)',
      'insp.voiceTxt': 'Voice Line Text',
      'insp.varName': 'Variable Name',
      'insp.varVal': 'Variable Value',
      'insp.roBanner': 'Read-only C# script projection. Edit the C# script below and click "Re-parse Scripts" to update.',
      'insp.sourceLoc': 'Declaration Source',
      'insp.handlerSpan': 'Handler Method',
      'insp.triggerSummary': 'Trigger Summary',
      'insp.anchor': 'Anchor',
      'insp.directCmd': 'Direct Command',
      'insp.confirmKey': 'Confirm Action',
      'insp.extractedCmds': 'Extracted Commands',
      'insp.extractedMuts': 'Extracted Mutations',
      'insp.extractedHotkeys': 'Extracted Hotkeys',
      'insp.cooldown': 'Cooldown',
      'insp.note': 'Note',
      'insp.uncoveredTitle': 'Uncovered Critical Mechanics',
      'col.level': 'Level',
      'col.severity': 'Severity',
      'col.code': 'Code',
      'col.message': 'Message',
      'col.location': 'Location',
      'report.notRun': 'Not validated',
      'report.emptyHint': 'Click Fast Validate in the header, or click Full Multi-Path to run all kill-speed & branch trajectories.',
      'report.passBadge': 'PASS · {0} err',
      'report.failBadge': 'FAIL · {0} err',
      'script.hint': 'Auto-reloads & re-parses on Save (Ctrl+S)',
      'raw.title': 'Raw JSON',
      'toast.connected': 'Studio ready',
      'toast.loaded': 'Timeline loaded',
      'toast.encOnlyLoaded': 'Switched to Encounter-only mode',
      'toast.validating': 'Running validation...',
      'toast.saving': 'Saving changes...',
      'toast.deploying': 'Deploying to AEAssist4...',
      'toast.saved': 'Saved {0} file(s) ({1} backup)',
      'toast.savedAndParsed': 'Saved {0} file(s) & auto-reloaded projection',
      'toast.deployed': 'Deployed {0} file(s) ({1} backup)',
      'toast.undone': 'Undid last change',
      'toast.deleted': 'Node deleted',
      'toast.added': 'Node added',
      'toast.noJob': 'No job timeline loaded; staying in Encounter mode',
      'toast.jsonErr': 'JSON syntax error: ',
      'toast.jsonApplied': 'Raw JSON applied',
      'toast.reparsedOk': 'Scripts re-parsed (0 errors)',
      'toast.reparsedErr': 'Script parse reported {0} error(s)',
      'toast.reloadedOk': 'Reloaded scripts from disk & re-parsed',
      'toast.copiedSnippet': 'Copied OnMechanic C# snippet to clipboard',
      'confirm.managedRepoOverwrite': 'This file belongs to remote-managed timeline repository "{0}". Future repository updates will overwrite in-place edits (backups are kept in .backups/). Deploying to "local" is recommended.\n\nOverwrite in place anyway?',
      'busy.init': 'Initializing Studio workspace…',
      'busy.initHint': 'Scanning timelines and parsing loaded scripts…',
      'busy.loadingJob': 'Loading job timeline & compiling C# scripts…',
      'busy.loadingJobHint': 'First-time Roslyn compilation & capability analysis may take 1–5s…',
      'busy.loadingEnc': 'Loading encounter timeline…',
      'busy.loadingEncHint': 'Reading encounter phases & mechanics…',
      'busy.clearingJob': 'Switching to encounter-only mode…',
      'busy.reparsing': 'Compiling & parsing C# scripts…',
      'busy.reloading': 'Reloading scripts from disk & parsing…',
      'busy.saving': 'Saving changes…',
      'busy.savingAndParsing': 'Saving & auto-reloading projection…',
      'busy.deploying': 'Deploying to AEAssist4…',
      'busy.validatingFast': 'Running fast validation (L1–L5)…',
      'busy.validatingFull': 'Running full multi-path validation (L1–L5)…',
      'busy.validatingEnc': 'Running encounter validation (L1–L2)…',
      'brand.title': 'Timeline Studio',
      'page.title': 'AEAssist4 Timeline Studio',
      'aria.language': 'Interface Language',
      'file.loading': 'Loading…',
      'unit.pxPerSec': '{0} px/s',
      'unit.cd': 'CD {0}',
      'unit.win': 'win {0}',
      'unit.phaseBound': 'phase-bound',
      'label.global': 'Global',
      'label.watch': 'Watch',
      'label.handler': 'Handler',
      'label.newMechanic': 'New Mechanic',
      'label.defaultVoiceText': 'Phase',
      'label.actionIdPrefix': 'actionId:{0}',
      'label.mutation': 'Mutation',
      'label.hotkey': 'Hotkey',
      'label.holdBurst': 'Hold Burst',
      'label.langZh': 'ZH',
      'label.langEn': 'EN',
      'insp.metadataTitle': 'Timeline Metadata',
      'insp.encTitle': 'Encounter Title',
      'insp.jobTitle': 'Job Timeline Title',
      'insp.targets': 'Targets',
      'insp.targetDataId': 'Data ID: {0}',
      'insp.namePhZh': 'Chinese name',
      'insp.namePhEn': 'English name',
      'report.pass': 'PASS',
      'report.fail': 'FAIL',
      'report.summaryPass': 'Validation passed ({0} error(s), {1} warning(s))',
      'report.summaryFail': 'Validation failed ({0} error(s), {1} warning(s))',
      'metric.durationMs': 'Duration(ms)',
      'metric.dps': 'DPS',
      'metric.baselineDps': 'Baseline DPS',
      'metric.dpsRatio': 'DPS Ratio',
      'metric.gcdUptime': 'GCD Uptime',
      'metric.mitigationsFired': 'Mitigations Fired',
      'metric.mitigationsExpected': 'Mitigations Expected',
      'metric.trajectories': 'Trajectories',
      'metric.avgFrameMs': 'Avg Frame(ms)',
      'metric.maxFrameMs': 'Max Frame(ms)',
      'metric.phasesVisited': 'Phases Visited',
      'trig.unknown': 'Unknown',
      'trig.hpBelow': 'HP<{0}%',
      'trig.castStart': 'Cast {0}',
      'trig.castFinish': 'Cast End {0}',
      'trig.actionEffect': 'Effect {0}',
      'trig.actorSpawn': 'Spawn {0}',
      'trig.actorDespawn': 'Despawn {0}',
      'trig.actorDespawnAll': 'Despawn All {0}',
      'trig.targetableOn': 'Targetable',
      'trig.targetableOff': 'Untargetable',
      'trig.voiceYell': 'Yell #{0}',
      'trig.statusGain': 'Status +{0}',
      'trig.statusLose': 'Status -{0}',
      'trig.headmarker': 'Marker #{0}',
      'trig.tether': 'Tether #{0}',
      'trig.mapEffect': 'Map[{0}]={1}',
      'trig.directorUpdate': 'Director #{0}',
      'trig.actionTimeline': 'Anim #{0}',
      'trig.trigger': 'Trigger',
      'react.onPhaseEnter': 'Enter phase {0}',
      'react.atPhaseTime': 'Phase {0} @ {1}',
      'react.onStatusApplied': 'Status #{0}{1}',
      'react.onStatusRemoved': 'Status removed #{0}{1}',
      'react.onCountdown': 'Countdown -{0}',
      'react.onPullInit': 'Pull init',
      'react.onStatusStacks': ' ≥{0} stacks',
      'react.onBossCast': 'Boss cast {0}',
      'react.onCombatEvent': 'Combat event {0}',
      'react.onPhaseFrame': 'Phase {0} every frame'
    },
    'ja': {
      'file.encounter': 'コンテンツ軸 (.encounter.json)',
      'file.job': 'ジョブ軸 (.job.json)',
      'file.encounterPh': '.encounter.json パスを入力',
      'file.jobPh': '.job.json パスを入力',
      'file.selectEnc': '-- コンテンツ軸を選択 --',
      'file.selectJob': '-- ジョブ軸を選択 --',
      'file.encounterOnlyOpt': '-- コンテンツ軸のみ（ジョブなし） --',
      'file.noMatchingJobs': '（このコンテンツのジョブ軸はありません）',
      'file.unloaded': 'タイムライン未読込',
      'file.encOnlyTag': 'コンテンツのみ',
      'mode.combined': '統合編集',
      'mode.encounter': 'コンテンツ軸のみ',
      'btn.load': '読込',
      'btn.validateFast': '高速検証 (L1–L5)',
      'btn.validateFull': '完全マルチパス検証 (L1–L5)',
      'btn.validateEnc': '検証 (L1–L2)',
      'btn.save': '保存',
      'btn.deploy': '配備',
      'btn.rawJson': '生 JSON エディタ',
      'btn.addPhase': '+ フェーズ',
      'btn.editPhase': '✎ フェーズ',
      'btn.fit': '全体表示',
      'btn.addScript': '+ スクリプト追加',
      'btn.delScript': '削除',
      'btn.reparse': 'スクリプト再解析 (Ctrl+Enter)',
      'btn.reparseTop': '再解析',
      'btn.reloadParse': 'ディスクから再読込・解析',
      'btn.reloadTop': '再読込',
      'btn.copySnippet': 'C# スニペットをコピー',
      'btn.apply': '適用',
      'btn.close': '閉じる',
      'opt.autoSyncHash': 'encounterHash を自動同期',
      'help.shortcuts': 'ショートカット',
      'help.undo': '元に戻す',
      'help.save': '保存＆自動再解析',
      'help.reparse': 'C# スクリプトを再解析',
      'help.nudge': '選択ノード微調整 ±0.1s (Shift ±1s)',
      'help.del': '選択ノードを削除',
      'help.dbl': 'レーンの空白をダブルクリックで追加',
      'view.single': '単一フェーズ',
      'view.pathPrefix': 'パス: ',
      'flow.in': '入口 ←',
      'flow.out': '出口 →',
      'flow.initial': '初期フェーズ',
      'flow.unreachable': '(到達不可)',
      'flow.local': '長さ:',
      'flow.addTrans': '+ 遷移追加',
      'flow.pathBanner': '線形パスプレビュー（ランダムプール展開）:',
      'flow.pathHint': 'フェーズ枠または上部タブで単一フェーズ編集に戻ります',
      'pool.badge': '🎲 ランダムプール',
      'pool.orderLabel': '🎲 順番:',
      'pool.intraTag': 'プール内',
      'pool.exitTag': 'プール外',
      'track.phaseHeader': 'Phase 区分',
      'track.rulerPath': '全体パスタイムライン',
      'track.rulerPhase': 'Phase: ',
      'track.winTitle': '履行 / 状態',
      'track.winSub': '選択不可 / 無敵',
      'track.evTitle': 'ボスギミック',
      'track.evSub': '全体 / 強攻撃 / ギミック',
      'track.trTitle': 'フェーズ遷移',
      'track.trSub': '遷移トリガー',
      'track.burstTitle': 'バースト制御',
      'track.burstSub': '温存 / バースト許可',
      'track.mitTitle': 'ギミック監視・軽減',
      'track.mitSub': 'OnMechanic + CD カバー',
      'track.ruleTitle': 'リアクティブ監視',
      'track.ruleSub': 'Phase / Status / Cast / Event',
      'track.scriptsLbl': 'スクリプト:',
      'burst.hold': 'バースト温存',
      'burst.allow': 'バースト',
      'tab.table': 'タイムライン明細',
      'tab.report': '検証レポート',
      'tab.scripts': 'C# スクリプト',
      'table.all': 'すべて',
      'table.catEvent': 'ギミック',
      'table.catWindow': '履行',
      'table.catBurst': 'バースト',
      'table.catMit': 'ギミック監視',
      'table.catRule': 'リアクティブ',
      'table.searchPh': '名前・スキル・ハンドラ・ファイル名で検索...',
      'table.time': '時刻',
      'table.cat': '種別',
      'table.name': '名前 / アクション',
      'table.params': 'パラメータ',
      'table.state': 'ソース位置',
      'table.actions': '操作',
      'table.lead': '先行',
      'table.addMit': '📋 C#',
      'table.jumpCode': '↗ コード',
      'table.empty': '該当する項目がありません。トラック左の「+」や空白ダブルクリックで追加できます。',
      'action.groupRecommended': '推奨軽減・ノックバック無効',
      'action.groupOther': 'その他のコマンド',
      'action.groupMutations': '設定トグル',
      'action.groupHotkeys': 'ホットキー',
      'action.groupScripts': 'C# スクリプト関数',
      'action.customOpt': 'カスタムキー…',
      'action.customPh': 'カスタムキー名を入力',
      'scope.party': 'パーティ',
      'scope.self': '自身',
      'scope.ally': '味方',
      'insp.title': 'インスペクタ',
      'insp.none': '未選択',
      'insp.summaryTitle': 'フェーズ概要',
      'insp.events': 'ギミック数',
      'insp.windows': '履行ウィンドウ',
      'insp.transitions': '遷移数',
      'insp.mits': '軽減数',
      'insp.tipsTitle': '操作ヒント',
      'insp.tip1': '明細行やガントバーをクリックすると連動して表示されます',
      'insp.tip2': '← / → キーで ±0.1s 微調整（Shift ±1s）',
      'insp.tip3': 'トラックの「+」や空白ダブルクリックで追加、各ボタンや項目名にホバーで解説表示',
      'insp.advanced': '詳細フィールド',
      'insp.id': 'ID',
      'insp.name': '名前',
      'insp.offsetMs': 'ローカル時刻 (s)',
      'insp.durationMs': '継続時間 (s)',
      'insp.castMs': '詠唱時間 (s)',
      'insp.impactMs': '着弾判定 (s)',
      'insp.actionId': 'Action ID',
      'insp.kind': 'ギミック種別',
      'insp.damageType': 'ダメージ属性',
      'insp.severity': '危険度',
      'insp.skippable': '高火力時スキップ可',
      'insp.tags': 'タグ (カンマ区切り)',
      'insp.phase': 'フェーズ',
      'insp.windowType': 'ウィンドウ種別',
      'insp.targetId': 'Target ID',
      'insp.startMs': '開始 (s)',
      'insp.endMs': '終了 (s)',
      'insp.fromPhase': '遷移元',
      'insp.targetPhase': '遷移先',
      'insp.priority': '優先度',
      'insp.trigKind': 'トリガー種別',
      'insp.jumpToTarget': '遷移先フェーズへ移動 ↗',
      'insp.reentrant': '再突入可 (reentrant)',
      'insp.initialBtn': '初期フェーズに設定',
      'insp.alreadyInitial': '初期フェーズ',
      'insp.encLen': '総時間上限 (s)',
      'insp.burstLocal': 'フェーズ内時刻 (s)',
      'insp.globalStart': '全体基準時刻 (s)',
      'insp.mode': 'バーストモード',
      'insp.locked': 'ロック (上書き保護)',
      'insp.origin': '由来',
      'insp.linkedEvent': '対象イベント',
      'insp.mitTrigLocal': '発動時刻 (s)',
      'insp.leadMs': '先行入力 (s)',
      'insp.actionKind': 'アクション種別',
      'insp.targetKey': 'スキル / アクション',
      'insp.repeat': '反復設定',
      'insp.scriptPath': 'スクリプトパス',
      'insp.hpPct': 'HP しきい値 (%)',
      'insp.nameId': 'NPC Name ID',
      'insp.targetableChk': '選択可能に変化 (true)',
      'insp.voiceTxt': 'セリフ文字列',
      'insp.varName': '変数名',
      'insp.varVal': '変数値',
      'insp.roBanner': '読取専用 C# スクリプト投影：変更するには下の C# スクリプトを編集して「スクリプト再解析」を押してください。',
      'insp.sourceLoc': '宣言ソース位置',
      'insp.handlerSpan': 'ハンドラメソッド',
      'insp.triggerSummary': 'トリガー概要',
      'insp.anchor': 'アンカー',
      'insp.directCmd': '直接コマンド',
      'insp.confirmKey': '実行確認 (Confirm)',
      'insp.extractedCmds': '静的抽出コマンド',
      'insp.extractedMuts': '静的抽出設定トグル',
      'insp.extractedHotkeys': '静的抽出ホットキー',
      'insp.cooldown': 'リキャスト',
      'insp.note': 'メモ (Note)',
      'insp.uncoveredTitle': '未カバーの重要ギミック',
      'col.level': 'レベル',
      'col.severity': '重要度',
      'col.code': 'コード',
      'col.message': 'メッセージ',
      'col.location': '場所',
      'report.notRun': '未検証',
      'report.emptyHint': '上部の「高速検証」または右の「完全マルチパス検証」で検証できます。',
      'report.passBadge': '合格 · {0} エラー',
      'report.failBadge': '不合格 · {0} エラー',
      'script.hint': '保存 (Ctrl+S) 後に自動で再読込・再解析されます',
      'raw.title': '生 JSON',
      'toast.connected': 'Studio 準備完了',
      'toast.loaded': 'タイムラインを読み込みました',
      'toast.encOnlyLoaded': 'コンテンツ軸のみに切り替えました',
      'toast.validating': '検証を実行中...',
      'toast.saving': '保存中...',
      'toast.deploying': 'AEAssist4 へ配備中...',
      'toast.saved': '{0} ファイルを保存（バックアップ {1}）',
      'toast.savedAndParsed': '{0} ファイルを保存し自動再解析しました',
      'toast.deployed': '{0} ファイルを配備（バックアップ {1}）',
      'toast.undone': '直前の変更を元に戻しました',
      'toast.deleted': 'ノードを削除しました',
      'toast.added': 'ノードを追加しました',
      'toast.noJob': 'ジョブ軸が未読込のため「コンテンツ軸のみ」を維持します',
      'toast.jsonErr': 'JSON 構文エラー: ',
      'toast.jsonApplied': 'JSON を適用しました',
      'toast.reparsedOk': 'スクリプトを再解析しました（エラー 0）',
      'toast.reparsedErr': 'スクリプト解析で {0} 件のエラー',
      'toast.reloadedOk': 'ディスクから再読込し再解析しました',
      'toast.copiedSnippet': 'OnMechanic C# スニペットをコピーしました',
      'confirm.managedRepoOverwrite': 'このファイルは外部管理リポジトリ「{0}」に属しています。今後の更新で上書きされます（旧版は .backups/ に退避）。「local」への配備を推奨します。\n\nこのまま上書き保存しますか？',
      'busy.init': 'Studio ワークスペースを初期化中…',
      'busy.initHint': 'タイムラインを検索しスクリプトを解析中…',
      'busy.loadingJob': 'ジョブ軸を読込・C# スクリプトをコンパイル中…',
      'busy.loadingJobHint': '初回 Roslyn コンパイルと能力解析には 1〜5 秒かかる場合があります…',
      'busy.loadingEnc': 'コンテンツ軸を読込中…',
      'busy.loadingEncHint': 'フェーズとギミックデータを読込中…',
      'busy.clearingJob': 'コンテンツ軸のみへ切替中…',
      'busy.reparsing': 'C# スクリプトをコンパイル・解析中…',
      'busy.reloading': 'ディスクから再読込・解析中…',
      'busy.saving': '保存中…',
      'busy.savingAndParsing': '保存＆自動再解析中…',
      'busy.deploying': 'AEAssist4 へ配備中…',
      'busy.validatingFast': '高速検証 (L1–L5) を実行中…',
      'busy.validatingFull': '完全マルチパス検証 (L1–L5) を実行中…',
      'busy.validatingEnc': 'コンテンツ軸検証 (L1–L2) を実行中…',
      'brand.title': 'Timeline Studio',
      'page.title': 'AEAssist4 Timeline Studio',
      'aria.language': '表示言語',
      'file.loading': '読込中…',
      'unit.pxPerSec': '{0} px/s',
      'unit.cd': 'CD {0}',
      'unit.win': '窓 {0}',
      'unit.phaseBound': 'フェーズ限定',
      'label.global': '全体',
      'label.watch': '監視',
      'label.handler': 'ハンドラ',
      'label.newMechanic': '新規ギミック',
      'label.defaultVoiceText': 'フェーズ',
      'label.actionIdPrefix': 'ActionID:{0}',
      'label.mutation': '設定トグル',
      'label.hotkey': 'ホットキー',
      'label.holdBurst': 'バースト温存',
      'label.langZh': '中',
      'label.langEn': 'EN',
      'insp.metadataTitle': 'タイムライン情報',
      'insp.encTitle': 'コンテンツ名',
      'insp.jobTitle': 'ジョブ軸名',
      'insp.targets': 'ターゲット一覧',
      'insp.targetDataId': 'Data ID: {0}',
      'insp.namePhZh': '中国語名',
      'insp.namePhEn': '英語名 (English)',
      'report.pass': '合格',
      'report.fail': '不合格',
      'report.summaryPass': '検証合格（エラー {0}、警告 {1}）',
      'report.summaryFail': '検証不合格（エラー {0}、警告 {1}）',
      'metric.durationMs': '総時間(ms)',
      'metric.dps': 'DPS',
      'metric.baselineDps': '基準DPS',
      'metric.dpsRatio': 'DPS比',
      'metric.gcdUptime': 'GCD稼働率',
      'metric.mitigationsFired': '発動軽減数',
      'metric.mitigationsExpected': '予定軽減数',
      'metric.trajectories': '検証ルート数',
      'metric.avgFrameMs': '平均フレーム(ms)',
      'metric.maxFrameMs': '最大フレーム(ms)',
      'metric.phasesVisited': '通過フェーズ数',
      'trig.unknown': '不明',
      'trig.hpBelow': 'HP<{0}%',
      'trig.castStart': '詠唱 {0}',
      'trig.castFinish': '詠唱完 {0}',
      'trig.actionEffect': '着弾 {0}',
      'trig.actorSpawn': '出現 {0}',
      'trig.actorDespawn': '消滅 {0}',
      'trig.actorDespawnAll': '全消滅 {0}',
      'trig.targetableOn': 'ターゲット可',
      'trig.targetableOff': 'ターゲット不可',
      'trig.voiceYell': 'セリフ #{0}',
      'trig.statusGain': 'バフ+{0}',
      'trig.statusLose': 'バフ-{0}',
      'trig.headmarker': 'マーカー #{0}',
      'trig.tether': '線 #{0}',
      'trig.mapEffect': 'マップ[{0}]={1}',
      'trig.directorUpdate': '演出 #{0}',
      'trig.actionTimeline': 'アニメ #{0}',
      'trig.trigger': 'トリガー',
      'react.onPhaseEnter': 'フェーズ突入 {0}',
      'react.atPhaseTime': 'フェーズ {0} @ {1}',
      'react.onStatusApplied': 'ステータス #{0}{1}',
      'react.onStatusRemoved': 'ステータス解除 #{0}{1}',
      'react.onCountdown': 'カウントダウン -{0}',
      'react.onPullInit': '開幕初期化',
      'react.onStatusStacks': ' ≥{0}スタック',
      'react.onBossCast': 'ボス詠唱 {0}',
      'react.onCombatEvent': '戦闘イベント {0}',
      'react.onPhaseFrame': 'フェーズ {0} 毎フレーム'
    }
  };

  S.API_ERRORS = {
    'zh-CN': {
      'STUDIO-FORBIDDEN-HOST': '拒绝非本机主机访问',
      'STUDIO-FORBIDDEN-ORIGIN': '拒绝非法来源请求',
      'STUDIO-UNAUTHORIZED': '会话令牌无效或已过期，请刷新页面',
      'STUDIO-NOT-FOUND': '请求的接口或资源不存在',
      'STUDIO-INTERNAL-ERROR': '服务内部错误',
      'STUDIO-UNSUPPORTED-MEDIA-TYPE': '不支持的请求内容类型',
      'STUDIO-BODY-TOO-LARGE': '请求体过大，超出限制',
      'STUDIO-EMPTY-BODY': '请求体为空',
      'STUDIO-INVALID-JSON': 'JSON 格式无效',
      'STUDIO-PATH-EMPTY': '文件路径不能为空',
      'STUDIO-PATH-INVALID-CHARS': '文件路径包含非法字符',
      'STUDIO-PATH-TRAVERSAL': '不允许跨目录路径穿越',
      'STUDIO-PATH-DISALLOWED-EXT': '不支持该文件扩展名',
      'STUDIO-PATH-OUTSIDE-ROOT': '文件路径超出允许的工作目录范围',
      'STUDIO-SCRIPT-PATH-EMPTY': '脚本路径不能为空',
      'STUDIO-SCRIPT-PATH-INVALID': '脚本相对路径无效',
      'STUDIO-SCRIPT-PATH-DUPLICATE': '存在重复的脚本路径',
      'STUDIO-SCRIPT-OUTSIDE-DIR': '脚本路径超出职业轴脚本目录',
      'STUDIO-SCRIPT-NO-JOB-PATH': '未加载职业轴路径，无法解析或写入脚本',
      'STUDIO-SCRIPT-SECURITY-ERROR': '脚本未通过安全沙箱检查',
      'STUDIO-LOAD-NO-TARGET': '未指定要加载的副本轴或职业轴文件',
      'STUDIO-ENCOUNTER-NOT-FOUND': '未找到指定的副本轴文件',
      'STUDIO-JOB-NOT-FOUND': '未找到指定的职业轴文件',
      'STUDIO-CLEAR-JOB-NO-ENCOUNTER': '清空职业轴时必须保留有效的副本轴',
      'STUDIO-MISSING-ENCOUNTER-JSON': '缺少副本轴 JSON 内容',
      'STUDIO-MISSING-SCHEDULE': '副本轴缺少 schedule 字段',
      'STUDIO-MISSING-VALIDATE-TARGET': '缺少待校验的副本轴或职业轴内容',
      'STUDIO-INVALID-LEVELS': '无效的校验层级参数',
      'STUDIO-MISSING-JOB-JSON': '缺少职业轴 JSON 内容',
      'STUDIO-INVALID-SAVE-MODE': '无效的保存模式',
      'STUDIO-MISSING-SAVE-TARGET': '缺少待保存的目标文件',
      'STUDIO-SAVE-VALIDATION-FAILED': '部署前校验未通过，请查看校验报告',
      'STUDIO-READONLY-BUNDLED': '内置只读时间轴禁止原位覆盖，请使用「部署」保存到 local 仓库',
      'STUDIO-MANAGED-REPO-INPLACE': '该时间轴属于远端托管仓库「{repoId}」，更新仓库时会覆盖原位修改，建议部署到 local 仓库'
    },
    'en': {
      'STUDIO-FORBIDDEN-HOST': 'Forbidden host header',
      'STUDIO-FORBIDDEN-ORIGIN': 'Forbidden request origin',
      'STUDIO-UNAUTHORIZED': 'Invalid or expired Studio session token — please reload',
      'STUDIO-NOT-FOUND': 'Requested endpoint or resource was not found',
      'STUDIO-INTERNAL-ERROR': 'Internal server error',
      'STUDIO-UNSUPPORTED-MEDIA-TYPE': 'Unsupported media type',
      'STUDIO-BODY-TOO-LARGE': 'Request body exceeds size limit',
      'STUDIO-EMPTY-BODY': 'Request body is empty',
      'STUDIO-INVALID-JSON': 'Invalid JSON payload',
      'STUDIO-PATH-EMPTY': 'File path must not be empty',
      'STUDIO-PATH-INVALID-CHARS': 'File path contains invalid characters',
      'STUDIO-PATH-TRAVERSAL': 'Directory traversal is not allowed',
      'STUDIO-PATH-DISALLOWED-EXT': 'Disallowed file extension',
      'STUDIO-PATH-OUTSIDE-ROOT': 'File path is outside allowed workspace roots',
      'STUDIO-SCRIPT-PATH-EMPTY': 'Script path must not be empty',
      'STUDIO-SCRIPT-PATH-INVALID': 'Invalid relative script path',
      'STUDIO-SCRIPT-PATH-DUPLICATE': 'Duplicate script path',
      'STUDIO-SCRIPT-OUTSIDE-DIR': 'Script path escapes the job script directory',
      'STUDIO-SCRIPT-NO-JOB-PATH': 'No job file path is active for script resolution',
      'STUDIO-SCRIPT-SECURITY-ERROR': 'Script failed security sandbox check',
      'STUDIO-LOAD-NO-TARGET': 'No encounter or job file specified to load',
      'STUDIO-ENCOUNTER-NOT-FOUND': 'Encounter file not found',
      'STUDIO-JOB-NOT-FOUND': 'Job timeline file not found',
      'STUDIO-CLEAR-JOB-NO-ENCOUNTER': 'Cannot clear job timeline without an active encounter',
      'STUDIO-MISSING-ENCOUNTER-JSON': 'Missing encounter JSON payload',
      'STUDIO-MISSING-SCHEDULE': 'Encounter JSON is missing the schedule object',
      'STUDIO-MISSING-VALIDATE-TARGET': 'Nothing to validate (provide encounter or job JSON)',
      'STUDIO-INVALID-LEVELS': 'Invalid validation levels parameter',
      'STUDIO-MISSING-JOB-JSON': 'Missing job JSON payload',
      'STUDIO-INVALID-SAVE-MODE': 'Invalid save mode',
      'STUDIO-MISSING-SAVE-TARGET': 'No target file specified to save',
      'STUDIO-SAVE-VALIDATION-FAILED': 'Pre-deploy validation failed — see the Validation tab',
      'STUDIO-READONLY-BUNDLED': 'Read-only bundled timelines cannot be overwritten in place; deploy to "local" instead',
      'STUDIO-MANAGED-REPO-INPLACE': 'Timeline belongs to managed repository "{repoId}"; updates will overwrite in-place edits. Deploy to "local" instead'
    },
    'ja': {
      'STUDIO-FORBIDDEN-HOST': '許可されていないホストです',
      'STUDIO-FORBIDDEN-ORIGIN': '許可されていないオリジンです',
      'STUDIO-UNAUTHORIZED': 'セッショントークンが無効です。ページを再読込してください',
      'STUDIO-NOT-FOUND': 'エンドポイントまたはリソースが見つかりません',
      'STUDIO-INTERNAL-ERROR': '内部サーバーエラー',
      'STUDIO-UNSUPPORTED-MEDIA-TYPE': '未対応のメディアタイプです',
      'STUDIO-BODY-TOO-LARGE': 'リクエストボディが大きすぎます',
      'STUDIO-EMPTY-BODY': 'リクエストボディが空です',
      'STUDIO-INVALID-JSON': 'JSON 形式が不正です',
      'STUDIO-PATH-EMPTY': 'ファイルパスが空です',
      'STUDIO-PATH-INVALID-CHARS': 'ファイルパスに不正な文字が含まれています',
      'STUDIO-PATH-TRAVERSAL': 'ディレクトリトラバーサルは許可されていません',
      'STUDIO-PATH-DISALLOWED-EXT': '許可されていない拡張子です',
      'STUDIO-PATH-OUTSIDE-ROOT': '許可されたワークスペース外のパスです',
      'STUDIO-SCRIPT-PATH-EMPTY': 'スクリプトパスが空です',
      'STUDIO-SCRIPT-PATH-INVALID': '不正なスクリプト相対パスです',
      'STUDIO-SCRIPT-PATH-DUPLICATE': '重複するスクリプトパスです',
      'STUDIO-SCRIPT-OUTSIDE-DIR': 'ジョブ軸ディレクトリ外のスクリプトパスです',
      'STUDIO-SCRIPT-NO-JOB-PATH': 'ジョブ軸パスが未設定のためスクリプトを処理できません',
      'STUDIO-SCRIPT-SECURITY-ERROR': 'スクリプトがセキュリティチェックに違反しています',
      'STUDIO-LOAD-NO-TARGET': '読み込むファイルが指定されていません',
      'STUDIO-ENCOUNTER-NOT-FOUND': 'コンテンツ軸ファイルが見つかりません',
      'STUDIO-JOB-NOT-FOUND': 'ジョブ軸ファイルが見つかりません',
      'STUDIO-CLEAR-JOB-NO-ENCOUNTER': 'コンテンツ軸がないためジョブ軸を解除できません',
      'STUDIO-MISSING-ENCOUNTER-JSON': 'コンテンツ軸 JSON が不足しています',
      'STUDIO-MISSING-SCHEDULE': 'schedule フィールドが不足しています',
      'STUDIO-MISSING-VALIDATE-TARGET': '検証対象がありません',
      'STUDIO-INVALID-LEVELS': '無効な検証レベルです',
      'STUDIO-MISSING-JOB-JSON': 'ジョブ軸 JSON が不足しています',
      'STUDIO-INVALID-SAVE-MODE': '無効な保存モードです',
      'STUDIO-MISSING-SAVE-TARGET': '保存対象ファイルが指定されていません',
      'STUDIO-SAVE-VALIDATION-FAILED': '配備前の検証に失敗しました。検証タブを確認してください',
      'STUDIO-READONLY-BUNDLED': '同梱の読み取り専用タイムラインは上書きできません。「local」へ配備してください',
      'STUDIO-MANAGED-REPO-INPLACE': '外部管理リポジトリ「{repoId}」のファイルです。更新時に上書きされるため「local」への配備を推奨します'
    }
  };

  S.DIAG_MESSAGES = {
    'zh-CN': {
      'L1-ENCOUNTER-ID-MISMATCH': '职业轴绑定的副本 ID（{jobEncounterId}）与当前副本轴（{encounterId}）不匹配',
      'L1-ENCOUNTER-HASH-MISMATCH': '副本指纹 encounterHash 不匹配（期望 {expected}，实际 {actual}）',
      'L1-FOCUS-PARTIAL-ADD-OVERLAP': '多小怪阶段中 focus 目标「{focusTargetId}」与 aoe 目标「{aoeTargetId}」重叠，但同阶段 focus 目标「{partialFocusTargetId}」未完整覆盖该小怪窗口',
      'L1-INVALID-SCRIPT-PATH': '脚本路径「{path}」无效：{reason}',
      'L1-SCRIPT-NOT-FOUND': '未找到脚本文件：{path}',
      'L2-UNREACHABLE-PHASE': '阶段「{phaseId}」从初始阶段不可达',
      'L2-INESCAPABLE-CYCLE': '检测到无法跳出的阶段死循环：{phases}',
      'L2-DUPLICATE-TRANSITION': '阶段「{phaseId}」存在重复的跳转触发器：{trigger}',
      'L2-OVERLAPPING-SYNCPOINT': '阶段「{phaseId}」存在重叠的同步点窗口',
      'L2-PACKET-ONLY-TRIGGER-NO-FALLBACK': '阶段「{phaseId}」的仅封包触发器（{trigger}）缺少回退条件',
      'L3-MISSING-CAPABILITY-MANIFEST': '未找到 ACR「{acrId}」的能力清单',
      'L3-UNKNOWN-COMMAND': 'ACR「{acrId}」不支持技能指令：{key}',
      'L3-UNKNOWN-ACTION': 'ACR「{acrId}」不支持动作键：{key}',
      'L3-UNKNOWN-MUTATION': 'ACR「{acrId}」不支持策略开关：{key}',
      'L3-UNKNOWN-HOTKEY': 'ACR「{acrId}」不支持快捷键：{key}',
      'L3-CD-CONFLICT': '技能「{command}」冷却冲突：两次触发间隔 {gapMs}ms 小于冷却 {cooldownMs}ms',
      'L4-FRAME-TIME-EXCEEDED': '脚本每帧耗时超标：平均 {avgMs}ms > 预算 {budgetMs}ms',
      'L5-DPS-REGRESSION': '轨迹「{trajectory}」DPS 退化（输出比 {ratio}）',
      'L5-MITIGATION-NOT-FIRED': '轨迹「{trajectory}」中针对事件「{eventId}」的技能「{command}」未触发',
      'L5-MITIGATION-REJECTED': '轨迹「{trajectory}」中针对事件「{eventId}」的技能「{command}」被拒绝',
      'L5-BURST-CONTROL-VIOLATED': '轨迹「{trajectory}」在阶段「{phaseId}」违反爆发控制约束'
    },
    'en': {
      'L1-ENCOUNTER-ID-MISMATCH': 'Job encounterId ({jobEncounterId}) does not match encounter ({encounterId})',
      'L1-ENCOUNTER-HASH-MISMATCH': 'encounterHash mismatch (expected {expected}, actual {actual})',
      'L1-FOCUS-PARTIAL-ADD-OVERLAP': 'Focus target "{focusTargetId}" overlaps aoe target "{aoeTargetId}" while peer focus target "{partialFocusTargetId}" does not cover the full add window',
      'L1-INVALID-SCRIPT-PATH': 'Invalid script path "{path}": {reason}',
      'L1-SCRIPT-NOT-FOUND': 'Script file not found: {path}',
      'L2-UNREACHABLE-PHASE': 'Phase "{phaseId}" is unreachable from the initial phase',
      'L2-INESCAPABLE-CYCLE': 'Inescapable phase cycle detected: {phases}',
      'L2-DUPLICATE-TRANSITION': 'Duplicate transition trigger in phase "{phaseId}": {trigger}',
      'L2-OVERLAPPING-SYNCPOINT': 'Overlapping sync points in phase "{phaseId}"',
      'L2-PACKET-ONLY-TRIGGER-NO-FALLBACK': 'Packet-only trigger ({trigger}) in phase "{phaseId}" has no fallback',
      'L3-MISSING-CAPABILITY-MANIFEST': 'Capability manifest not found for ACR "{acrId}"',
      'L3-UNKNOWN-COMMAND': 'Unknown command "{key}" for ACR "{acrId}"',
      'L3-UNKNOWN-ACTION': 'Unknown action "{key}" for ACR "{acrId}"',
      'L3-UNKNOWN-MUTATION': 'Unknown mutation "{key}" for ACR "{acrId}"',
      'L3-UNKNOWN-HOTKEY': 'Unknown hotkey "{key}" for ACR "{acrId}"',
      'L3-CD-CONFLICT': 'Cooldown conflict for "{command}": gap {gapMs}ms < cooldown {cooldownMs}ms',
      'L4-FRAME-TIME-EXCEEDED': 'Script frame budget exceeded: avg {avgMs}ms > budget {budgetMs}ms',
      'L5-DPS-REGRESSION': 'DPS regression on trajectory "{trajectory}" (ratio {ratio})',
      'L5-MITIGATION-NOT-FIRED': 'Command "{command}" did not fire for "{eventId}" on trajectory "{trajectory}"',
      'L5-MITIGATION-REJECTED': 'Command "{command}" was rejected for "{eventId}" on trajectory "{trajectory}"',
      'L5-BURST-CONTROL-VIOLATED': 'Burst control violated in phase "{phaseId}" on trajectory "{trajectory}"'
    },
    'ja': {
      'L1-ENCOUNTER-ID-MISMATCH': 'ジョブ軸の encounterId ({jobEncounterId}) がコンテンツ軸 ({encounterId}) と一致しません',
      'L1-ENCOUNTER-HASH-MISMATCH': 'encounterHash が一致しません（期待 {expected}、実際 {actual}）',
      'L1-FOCUS-PARTIAL-ADD-OVERLAP': 'focus 対象 "{focusTargetId}" が aoe 対象 "{aoeTargetId}" と重複していますが、同フェーズの focus 対象 "{partialFocusTargetId}" が対象区間全体を覆っていません',
      'L1-INVALID-SCRIPT-PATH': 'スクリプトパス "{path}" が不正です: {reason}',
      'L1-SCRIPT-NOT-FOUND': 'スクリプトが見つかりません: {path}',
      'L2-UNREACHABLE-PHASE': 'フェーズ "{phaseId}" は初期フェーズから到達不可です',
      'L2-INESCAPABLE-CYCLE': '脱出不能なフェーズ循環を検出しました: {phases}',
      'L2-DUPLICATE-TRANSITION': 'フェーズ "{phaseId}" に重複する遷移トリガーがあります: {trigger}',
      'L2-OVERLAPPING-SYNCPOINT': 'フェーズ "{phaseId}" の同期ポイントが重複しています',
      'L2-PACKET-ONLY-TRIGGER-NO-FALLBACK': 'フェーズ "{phaseId}" のパケット限定トリガー ({trigger}) にフォールバックがありません',
      'L3-MISSING-CAPABILITY-MANIFEST': 'ACR "{acrId}" の能力マニフェストが見つかりません',
      'L3-UNKNOWN-COMMAND': 'ACR "{acrId}" に未登録のコマンドです: {key}',
      'L3-UNKNOWN-ACTION': 'ACR "{acrId}" に未登録のアクションです: {key}',
      'L3-UNKNOWN-MUTATION': 'ACR "{acrId}" に未登録の設定キーです: {key}',
      'L3-UNKNOWN-HOTKEY': 'ACR "{acrId}" に未登録のホットキーです: {key}',
      'L3-CD-CONFLICT': '"{command}" のリキャスト競合: 間隔 {gapMs}ms < リキャスト {cooldownMs}ms',
      'L4-FRAME-TIME-EXCEEDED': 'スクリプト実行時間が上限を超過: 平均 {avgMs}ms > 上限 {budgetMs}ms',
      'L5-DPS-REGRESSION': 'ルート "{trajectory}" で DPS 低下（比率 {ratio}）',
      'L5-MITIGATION-NOT-FIRED': 'ルート "{trajectory}" の "{eventId}" で "{command}" が未発動です',
      'L5-MITIGATION-REJECTED': 'ルート "{trajectory}" の "{eventId}" で "{command}" が拒否されました',
      'L5-BURST-CONTROL-VIOLATED': 'ルート "{trajectory}" のフェーズ "{phaseId}" でバースト制御に違反しました'
    }
  };

  S.normalizeLang = function (raw) {
    if (!raw) return 'en';
    const v = String(raw).trim().toLowerCase();
    if (v.startsWith('zh')) return 'zh-CN';
    if (v.startsWith('ja')) return 'ja';
    return 'en';
  };

  function readMetaContent(name) {
    if (typeof document === 'undefined' || !document.querySelector) return '';
    const el = document.querySelector(`meta[name="${name}"]`);
    return (el && el.getAttribute('content')) ? el.getAttribute('content').trim() : '';
  }

  function readUrlQueryLang() {
    try {
      if (typeof window === 'undefined' || !window.location) return '';
      const q = new URLSearchParams(window.location.search || '').get('lang');
      if (!q || q.trim().toLowerCase() === 'auto') return '';
      return S.normalizeLang(q);
    } catch {
      return '';
    }
  }

  function detectNavigatorLang() {
    try {
      const list = Array.isArray(navigator.languages) && navigator.languages.length > 0
        ? navigator.languages
        : (navigator.language ? [navigator.language] : []);
      for (const raw of list) {
        if (!raw) continue;
        const v = String(raw).trim().toLowerCase();
        if (v.startsWith('zh')) return 'zh-CN';
        if (v.startsWith('ja')) return 'ja';
        if (v.startsWith('en')) return 'en';
      }
      if (list.length > 0) return S.normalizeLang(list[0]);
    } catch {}
    return '';
  }

  function detectInitialLang() {
    const qLang = readUrlQueryLang();
    if (qLang) return qLang;

    const metaLang = readMetaContent('ae-studio-lang');
    const metaSource = readMetaContent('ae-studio-lang-source').toLowerCase();
    if (metaSource === 'cli' && metaLang) return S.normalizeLang(metaLang);

    try {
      const saved = localStorage.getItem('ae4.studio.lang');
      if (saved) {
        const norm = S.normalizeLang(saved);
        if (S.I18N[norm]) return norm;
      }
    } catch {}

    const navLang = detectNavigatorLang();
    if (navLang) return navLang;

    if (metaLang) return S.normalizeLang(metaLang);
    return 'en';
  }

  S.reconcileServerLang = function (srv) {
    if (!srv || S.state.userToggledLangInSession || readUrlQueryLang()) return false;
    const srvLang = srv.defaultLang ? S.normalizeLang(srv.defaultLang) : '';
    const srvSrc = String(srv.langSource || '').toLowerCase();
    if (srvSrc === 'cli' && srvLang && srvLang !== S.state.lang) {
      S.state.lang = srvLang;
      return true;
    }
    return false;
  };

  S.state = {
    lang: detectInitialLang(),
    userToggledLangInSession: false,
    serverState: null,
    encounterDoc: null,
    jobDoc: null,
    scripts: [],
    activeScriptPath: '',
    projection: null,
    parseDiagnostics: [],
    highlightedSpan: null,
    editMode: 'combined',
    viewMode: 'phase',
    activePhaseId: 'global',
    selectedPathIndex: -1,
    enumeratedPaths: [],
    phasePools: [],
    phasePoolByPhaseId: {},
    poolOrders: {},
    nominalStarts: {},
    nominalDurations: {},
    phaseOrder: [],
    selected: null,
    lastReport: null,
    activeTab: 'table',
    drawerOpen: true,
    userZoomManual: false,
    inspectorAdvOpen: false,
    lastInspSelKey: null,
    _keepInspScrollOnce: false,
    tableCategory: 'all',
    tableQuery: '',
    undoStack: [],
    encounterDirty: false,
    jobDirty: false,
    rawModalTarget: 'job',
    toastTimer: null,
    toastSpec: null,
    helpHoverTimer: null,
    helpActiveEl: null,
    busy: false,
    busyTimer: null,
    busyStartAt: 0,
    busySpec: null
  };

  S.$ = id => document.getElementById(id);

  S.tLang = function (lang, key, ...args) {
    const table = S.I18N[lang] || S.I18N['en'];
    let val = table[key] ?? S.I18N['en'][key] ?? S.I18N['zh-CN'][key] ?? key;
    args.forEach((a, i) => { val = val.replace(`{${i}}`, String(a)); });
    return val;
  };

  S.t = function (key, ...args) {
    return S.tLang(S.state.lang, key, ...args);
  };

  S.fmtNamed = function (tpl, argsObj) {
    if (!tpl || !argsObj || typeof argsObj !== 'object') return tpl || '';
    return String(tpl).replace(/\{([a-zA-Z0-9_]+)\}/g, (m, k) => (argsObj[k] !== undefined && argsObj[k] !== null ? String(argsObj[k]) : m));
  };

  S.enumLabel = function (group, value, lang = S.state.lang) {
    if (value === null || value === undefined || value === '') return '';
    const strVal = String(value);
    const tryMap = map => {
      if (!map) return '';
      if (map[strVal]) return map[strVal];
      const lower = strVal.toLowerCase();
      for (const k of Object.keys(map)) {
        if (k.toLowerCase() === lower) return map[k];
      }
      return '';
    };
    return tryMap(S.ENUM_LABELS[lang] && S.ENUM_LABELS[lang][group])
      || tryMap(S.ENUM_LABELS['en'] && S.ENUM_LABELS['en'][group])
      || tryMap(S.ENUM_LABELS['zh-CN'] && S.ENUM_LABELS['zh-CN'][group])
      || strVal;
  };

  S.msToSecVal = ms => Math.round(Number(ms || 0) / 10) / 100;
  S.secToMs = sec => { const n = Number(sec); return Number.isFinite(n) ? Math.round(n * 1000) : 0; };
  S.fmtSec = ms => `${S.msToSecVal(ms)}s`;

  S.fmtMs = function (ms) {
    const v = Number(ms || 0), neg = v < 0;
    const totalCs = Math.round(Math.abs(v) / 10);
    const m = Math.floor(totalCs / 6000);
    const remS = ((totalCs - m * 6000) / 100).toFixed(2).padStart(5, '0');
    return `${neg ? '-' : ''}${String(m).padStart(2, '0')}:${remS}`;
  };

  S.fmtRulerTick = function (ms) {
    const totalS = Math.max(0, Math.round(Number(ms || 0) / 1000));
    const m = Math.floor(totalS / 60);
    return `${String(m).padStart(2, '0')}:${String(totalS - m * 60).padStart(2, '0')}`;
  };

  S.escapeHtml = str => String(str ?? '').replace(/&/g, '&amp;').replace(/</g, '&lt;').replace(/>/g, '&gt;').replace(/"/g, '&quot;').replace(/'/g, '&#39;');
  S.deepClone = obj => (obj ? JSON.parse(JSON.stringify(obj)) : null);

  S.getLocalization = () => (S.state.serverState && S.state.serverState.localization) || null;
  S.getGameDict = () => {
    const loc = S.getLocalization();
    return (loc && loc.gameDict) || null;
  };

  function getCaseInsensitiveProp(obj, key) {
    if (!obj || !key) return undefined;
    if (Object.prototype.hasOwnProperty.call(obj, key)) return obj[key];
    const lower = String(key).toLowerCase();
    for (const k of Object.keys(obj)) {
      if (k.toLowerCase() === lower) return obj[k];
    }
    return undefined;
  }

  S.locText = function (map, fallback = '', lang = S.state.lang) {
    if (map && typeof map === 'object') {
      const order = lang === 'zh-CN' ? ['zh-CN', 'zh-cn', 'en', 'ja'] : (lang === 'ja' ? ['ja', 'en', 'zh-CN', 'zh-cn'] : ['en', 'zh-CN', 'zh-cn', 'ja']);
      for (const k of order) {
        const v = map[k];
        if (typeof v === 'string' && v.trim()) return v.trim();
      }
      for (const v of Object.values(map)) {
        if (typeof v === 'string' && v.trim()) return v.trim();
      }
    }
    return fallback ? String(fallback) : '';
  };

  S.locActionById = function (actionId, lang = S.state.lang) {
    const num = Number(actionId || 0);
    if (!num) return '';
    const gd = S.getGameDict();
    const entry = gd && gd.actions && gd.actions[String(num)];
    return entry ? S.locText(entry, '', lang) : '';
  };

  S.locContentById = function (contentId, lang = S.state.lang) {
    const num = Number(contentId || 0);
    if (!num) return '';
    const gd = S.getGameDict();
    const entry = gd && gd.contents && gd.contents[String(num)];
    return entry ? S.locText(entry, '', lang) : '';
  };

  S.locTerritoryById = function (territoryId, lang = S.state.lang) {
    const num = Number(territoryId || 0);
    if (!num) return '';
    const gd = S.getGameDict();
    const entry = gd && gd.territories && gd.territories[String(num)];
    return entry ? S.locText(entry, '', lang) : '';
  };

  S.locTargetByDataId = function (dataId, lang = S.state.lang) {
    const num = Number(dataId || 0);
    if (!num) return '';
    const gd = S.getGameDict();
    const entry = gd && gd.targets && gd.targets[String(num)];
    return entry ? S.locText(entry, '', lang) : '';
  };

  S.locJobName = function (acrId, lang = S.state.lang) {
    if (!acrId) return '';
    const gd = S.getGameDict();
    const entry = gd && gd.jobs && getCaseInsensitiveProp(gd.jobs, acrId);
    return entry ? S.locText(entry, acrId, lang) : String(acrId);
  };

  S.locEncounterTitle = function (item, lang = S.state.lang) {
    if (!item) return '';
    return S.locText(item.titleI18n, '', lang)
      || (item.contentId ? S.locContentById(item.contentId, lang) : '')
      || (item.territoryId ? S.locTerritoryById(item.territoryId, lang) : '')
      || item.title || item.name || item.encounterId || item.id || '';
  };

  S.locJobTitle = function (item, lang = S.state.lang) {
    if (!item) return '';
    const direct = S.locText(item.titleI18n, '', lang);
    if (direct) return direct;
    const encTitle = (item.contentId ? S.locContentById(item.contentId, lang) : '')
      || (item.territoryId ? S.locTerritoryById(item.territoryId, lang) : '')
      || item.encounterId || '';
    const jobName = item.acrId ? S.locJobName(item.acrId, lang) : '';
    if (encTitle && jobName) return `${encTitle} · ${jobName} (${item.acrId})`;
    return item.title || item.name || item.acrId || '';
  };

  S.locPhaseName = function (ph, lang = S.state.lang) {
    if (!ph) return S.tLang(lang, 'label.global');
    return S.locText(ph.nameI18n, '', lang) || ph.name || ph.id || S.tLang(lang, 'label.global');
  };

  S.locEventName = function (ev, lang = S.state.lang) {
    if (!ev) return '';
    return S.locText(ev.nameI18n, '', lang)
      || (Number(ev.actionId || 0) > 0 ? S.locActionById(ev.actionId, lang) : '')
      || ev.name || ev.eventId || ev.id || '';
  };

  S.locTargetName = function (target, lang = S.state.lang) {
    if (!target) return '';
    return S.locText(target.nameI18n, '', lang)
      || (Number(target.dataId || 0) > 0 ? S.locTargetByDataId(target.dataId, lang) : '')
      || target.name || target.id || '';
  };

  S.locTargetId = function (targetId, lang = S.state.lang) {
    if (!targetId) return '';
    const sched = S.getSchedule && S.getSchedule();
    const list = (sched && Array.isArray(sched.targets)) ? sched.targets : [];
    const hit = list.find(t => t && t.id === targetId);
    return hit ? S.locTargetName(hit, lang) : String(targetId);
  };

  S.locWatchEventName = function (w, lang = S.state.lang) {
    if (!w) return '';
    const fromMap = S.locText(w.eventNameI18n, '', lang);
    if (fromMap) return fromMap;
    if (Number(w.actionId || 0) > 0) {
      const fromAction = S.locActionById(w.actionId, lang);
      if (fromAction) return fromAction;
    }
    if (w.eventId && S.buildEventLookup) {
      const info = S.buildEventLookup()[w.eventId];
      if (info && info.ev) {
        const fromEv = S.locEventName(info.ev, lang);
        if (fromEv) return fromEv;
      }
    }
    return w.eventName || w.eventId || (Number(w.actionId || 0) > 0 ? S.tLang(lang, 'label.actionIdPrefix', w.actionId) : '');
  };

  S.locNote = function (w, lang = S.state.lang) {
    if (!w) return '';
    const fromMap = S.locText(w.noteI18n, '', lang);
    if (fromMap) return fromMap;
    if (w.note) return String(w.note);
    const evName = S.locWatchEventName(w, lang);
    if (evName && (w.kind || w.severity)) {
      const meta = [w.kind ? S.enumLabel('eventKind', w.kind, lang) : '', w.severity ? S.enumLabel('severity', w.severity, lang) : ''].filter(Boolean).join('/');
      return meta ? `${evName} (${meta})` : evName;
    }
    return '';
  };

  S.getActiveCapabilityManifest = function () {
    const caps = (S.state.serverState && S.state.serverState.capabilities) || [];
    const acrId = S.state.jobDoc && S.state.jobDoc.acrId;
    if (!acrId) return caps[0] || null;
    return caps.find(c => c.acrId === acrId) || null;
  };

  S.getActiveProfile = function () {
    const profiles = (S.state.serverState && S.state.serverState.jobProfiles) || [];
    const acrId = S.state.jobDoc && S.state.jobDoc.acrId;
    if (!acrId) return null;
    return profiles.find(p => p.acrId === acrId) || null;
  };

  S.lookupCooldownMs = function (commandOrAction) {
    const profile = S.getActiveProfile();
    if (!profile || !Array.isArray(profile.mitigationProfile)) return 0;
    const hit = profile.mitigationProfile.find(m => m.command === commandOrAction || m.actionKey === commandOrAction);
    return hit ? Number(hit.cooldownMs || 0) : 0;
  };

  function resolveCatalogEntry(rawKey, profile) {
    if (!rawKey) return null;
    if (rawKey === 'util.anti_kb') {
      const mitHit = profile && Array.isArray(profile.mitigationProfile)
        ? profile.mitigationProfile.find(m => m.command === 'util.anti_kb')
        : null;
      const actKey = (mitHit && mitHit.actionKey) || ((profile && (profile.role === 'Healer' || profile.role === 'Caster')) ? 'surecast' : 'arms-length');
      return S.SKILL_CATALOG[actKey] || S.SKILL_CATALOG['arms-length'];
    }
    let cur = S.SKILL_CATALOG[rawKey];
    let guard = 0;
    while (cur && cur.aliasOf && guard++ < 4) {
      cur = S.SKILL_CATALOG[cur.aliasOf];
    }
    return cur || null;
  }

  function lookupAcrLocValue(acrLocBucket, locKey, lang) {
    if (!acrLocBucket || !locKey) return '';
    const order = lang === 'zh-CN' ? ['zh-CN', 'zh-cn', 'en'] : ['en', 'zh-CN', 'zh-cn'];
    for (const l of order) {
      const table = acrLocBucket[l];
      if (table && typeof table[locKey] === 'string' && table[locKey].trim()) return table[locKey].trim();
    }
    return '';
  }

  S.locSkillName = function (key, acrId = null, actionKind = 'command', lang = S.state.lang, profile = null) {
    if (!key) return '';
    const rawKey = String(key);
    const effAcrId = acrId || (S.state.jobDoc && S.state.jobDoc.acrId) || '';
    const loc = S.getLocalization();

    if (loc && effAcrId) {
      // 1. ACR embedded localization via mutationLabelKeys / hotkeyLabelKeys or direct key lookup
      const acrLocBucket = getCaseInsensitiveProp(loc.acrLoc, effAcrId);
      if (acrLocBucket) {
        const mutMap = getCaseInsensitiveProp(loc.mutationLabelKeys, effAcrId);
        const mutLocKey = mutMap && getCaseInsensitiveProp(mutMap, rawKey);
        if (mutLocKey) {
          const hit = lookupAcrLocValue(acrLocBucket, mutLocKey, lang);
          if (hit) return hit;
        }
        const hkMap = getCaseInsensitiveProp(loc.hotkeyLabelKeys, effAcrId);
        const hkLocKey = hkMap && getCaseInsensitiveProp(hkMap, rawKey);
        if (hkLocKey) {
          const hit = lookupAcrLocValue(acrLocBucket, hkLocKey, lang);
          if (hit) return hit;
        }
        const directHit = lookupAcrLocValue(acrLocBucket, rawKey, lang);
        if (directHit) return directHit;
      }

      // 2. commandActionKeys[acrId][key] -> actionKeys[acrId][actionKey] -> gameDict.actions[canonicalId][lang]
      const cmdMap = getCaseInsensitiveProp(loc.commandActionKeys, effAcrId);
      const actMap = getCaseInsensitiveProp(loc.actionKeys, effAcrId);
      if (cmdMap && actMap) {
        const mappedActionKey = getCaseInsensitiveProp(cmdMap, rawKey);
        if (mappedActionKey) {
          const canonId = getCaseInsensitiveProp(actMap, mappedActionKey);
          if (canonId) {
            const actName = S.locActionById(canonId, lang);
            if (actName) return actName;
          }
        }
      }

      // 3. actionKeys[acrId][key] -> gameDict.actions[canonicalId][lang]
      if (actMap) {
        const canonId = getCaseInsensitiveProp(actMap, rawKey);
        if (canonId) {
          const actName = S.locActionById(canonId, lang);
          if (actName) return actName;
        }
      }
    }

    // 4. Fallback to built-in SKILL_CATALOG -> cleaned key
    const activeProf = profile || S.getActiveProfile();
    const entry = resolveCatalogEntry(rawKey, activeProf);
    if (entry) {
      if (entry[lang]) return entry[lang];
      if (entry['en']) return entry['en'];
      if (entry['zh-CN']) return entry['zh-CN'];
    }
    if (rawKey.includes('.')) {
      const parts = rawKey.split('.');
      return parts[parts.length - 1] || rawKey;
    }
    return rawKey;
  };

  S.getSkillDisplayName = function (key, actionKind = 'command', profile = null) {
    const acrId = (profile && profile.acrId) || (S.state.jobDoc && S.state.jobDoc.acrId) || null;
    return S.locSkillName(key, acrId, actionKind, S.state.lang, profile);
  };

  S.locReactiveTriggerSummary = function (w, lang = S.state.lang) {
    if (!w) return '';
    const p = w.triggerParams;
    if (!p || typeof p !== 'object') return w.triggerSummary || '';
    const k = String(w.kind || '');
    if (k === 'OnPhaseEnter') {
      return S.tLang(lang, 'react.onPhaseEnter', p.phaseId || w.phaseId || '*');
    }
    if (k === 'AtPhaseTime') {
      return S.tLang(lang, 'react.atPhaseTime', p.phaseId || w.phaseId || '*', S.fmtMs(p.offsetMs ?? w.offsetMs ?? 0));
    }
    if (k === 'OnStatusApplied' || k === 'StatusApplied') {
      const stacks = Number(p.minStacks || 0) > 1 ? S.tLang(lang, 'react.onStatusStacks', p.minStacks) : '';
      const scope = p.statusScope ? ` (${p.statusScope})` : '';
      return S.tLang(lang, 'react.onStatusApplied', p.statusId ?? '?', `${stacks}${scope}`);
    }
    if (k === 'OnStatusRemoved' || k === 'StatusRemoved') {
      const scope = p.statusScope ? ` (${p.statusScope})` : '';
      return S.tLang(lang, 'react.onStatusRemoved', p.statusId ?? '?', scope);
    }
    if (k === 'OnCountdown' || k === 'Countdown') {
      return S.tLang(lang, 'react.onCountdown', S.fmtMs(p.offsetMs ?? w.offsetMs ?? 0));
    }
    if (k === 'OnPullInit' || k === 'PullInit') {
      return S.tLang(lang, 'react.onPullInit');
    }
    if (k === 'OnBossCast') {
      const actName = Number(p.castActionId || 0) > 0 ? (S.locActionById(p.castActionId, lang) || `#${p.castActionId}`) : '';
      const stage = p.castStage ? ` [${p.castStage}]` : '';
      const occ = Number(p.occurrence || 0) > 1 ? ` #${p.occurrence}` : '';
      return S.tLang(lang, 'react.onBossCast', `${actName}${stage}${occ}`.trim() || '?');
    }
    if (k === 'OnCombatEvent') {
      const parts = [];
      if (p.eventKind) parts.push(String(p.eventKind));
      if (Number(p.combatEventActionId || 0) > 0) parts.push(S.locActionById(p.combatEventActionId, lang) || `#${p.combatEventActionId}`);
      if (Number(p.actorDataId || 0) > 0) parts.push(S.locTargetByDataId(p.actorDataId, lang) || `#${p.actorDataId}`);
      if (Number(p.occurrence || 0) > 1) parts.push(`#${p.occurrence}`);
      return S.tLang(lang, 'react.onCombatEvent', parts.join(' ') || '?');
    }
    if (k === 'OnPhaseFrame') {
      return S.tLang(lang, 'react.onPhaseFrame', p.phaseId || w.phaseId || '*');
    }
    return w.triggerSummary || '';
  };

  S.locMetricKey = function (key, lang = S.state.lang) {
    if (!key) return '';
    const i18nKey = `metric.${key}`;
    const table = S.I18N[lang] || S.I18N['en'];
    return table[i18nKey] ?? S.I18N['en'][i18nKey] ?? key;
  };

  S.locFindingMessage = function (finding, lang = S.state.lang) {
    if (!finding) return '';
    const code = finding.code;
    const args = finding.args;
    const tpl = code && ((S.DIAG_MESSAGES[lang] && S.DIAG_MESSAGES[lang][code]) || (S.DIAG_MESSAGES['en'] && S.DIAG_MESSAGES['en'][code]));
    if (tpl && args && typeof args === 'object') {
      const enriched = Object.assign({}, args);
      if (enriched.command) {
        const disp = S.locSkillName(enriched.command, null, 'command', lang);
        if (disp && disp !== enriched.command) enriched.command = `${disp} (${enriched.command})`;
      }
      if (enriched.eventId && S.buildEventLookup) {
        const info = S.buildEventLookup()[enriched.eventId];
        if (info && info.ev) {
          const evDisp = S.locEventName(info.ev, lang);
          if (evDisp && evDisp !== enriched.eventId) enriched.eventId = `${evDisp} [${enriched.eventId}]`;
        }
      }
      return S.fmtNamed(tpl, enriched);
    }
    return finding.message || code || '';
  };

  S.locApiError = function (errOrPayload, lang = S.state.lang) {
    if (!errOrPayload) return '';
    const code = errOrPayload.errorCode || (errOrPayload.payload && errOrPayload.payload.errorCode);
    const args = errOrPayload.errorArgs || (errOrPayload.payload && errOrPayload.payload.errorArgs);
    const tpl = code && ((S.API_ERRORS[lang] && S.API_ERRORS[lang][code]) || (S.API_ERRORS['en'] && S.API_ERRORS['en'][code]));
    if (tpl) {
      const msg = args ? S.fmtNamed(tpl, args) : tpl;
      const detail = errOrPayload.error || errOrPayload.message || '';
      if (args && Object.keys(args).length > 0 && !tpl.includes('{')) {
        const argSummary = Object.values(args).filter(Boolean).join(' · ');
        return argSummary ? `${msg}: ${argSummary}` : msg;
      }
      if (code === 'STUDIO-INVALID-JSON' || code === 'STUDIO-INTERNAL-ERROR' || code === 'STUDIO-SCRIPT-SECURITY-ERROR') {
        return detail && detail !== msg ? `${msg} (${detail})` : msg;
      }
      return msg;
    }
    return errOrPayload.message || errOrPayload.error || String(errOrPayload);
  };

  S.collectSearchVariants = function (i18nMap, fallback, extras = []) {
    const out = [];
    if (i18nMap && typeof i18nMap === 'object') {
      for (const v of Object.values(i18nMap)) {
        if (typeof v === 'string' && v.trim()) out.push(v.trim());
      }
    }
    if (fallback) out.push(String(fallback));
    for (const ex of extras) {
      if (ex !== null && ex !== undefined && ex !== '') out.push(String(ex));
    }
    return out.join(' ');
  };

  S.pickRecommendedMitigation = function (evKind, profile = null, manifest = null) {
    const prof = profile || S.getActiveProfile();
    const man = manifest || S.getActiveCapabilityManifest();
    const mits = prof && Array.isArray(prof.mitigationProfile) ? prof.mitigationProfile : [];
    if (mits.length > 0) {
      const kindLower = String(evKind || 'Mechanic').toLowerCase();
      const matching = mits.filter(m =>
        Array.isArray(m.effectiveAgainst) && m.effectiveAgainst.some(k => String(k).toLowerCase() === kindLower)
      );
      const pool = matching.length > 0 ? matching.slice() : mits.slice();
      pool.sort((a, b) => Number(b.priority || 0) - Number(a.priority || 0));
      const best = pool[0];
      return { command: best.command, leadMs: Number(best.leadMs || 3000) };
    }
    const fallback = (man && Array.isArray(man.commandNames) && man.commandNames.find(c => c.startsWith('mit.') || c.startsWith('util.')))
      || (man && man.commandNames && man.commandNames[0])
      || 'mit.party.troubadour';
    return { command: fallback, leadMs: fallback === 'util.anti_kb' ? 2500 : 3000 };
  };

  function getScriptEntriesList() {
    const entries = new Set();
    for (const sc of S.state.scripts) {
      const re = /if\s*\(\s*name\s*==\s*"([^"]+)"/g;
      let m;
      while ((m = re.exec(sc.content || '')) !== null) entries.add(m[1]);
    }
    return Array.from(entries);
  }

  S.buildActionOptionGroups = function (actionKind, manifest, profile, currentValue) {
    const groups = [];
    const seen = new Set();
    const t = S.t;

    if (actionKind === 'command') {
      const mits = (profile && Array.isArray(profile.mitigationProfile)) ? profile.mitigationProfile : [];
      if (mits.length > 0) {
        const recOpts = [];
        for (const m of mits) {
          if (!m.command || seen.has(m.command)) continue;
          seen.add(m.command);
          const name = S.getSkillDisplayName(m.command, 'command', profile);
          const cdS = m.cooldownMs ? S.fmtSec(m.cooldownMs) : '';
          const scopeLbl = m.scope ? t(`scope.${m.scope}`) : '';
          const meta = [cdS, scopeLbl].filter(Boolean).join(' ');
          recOpts.push({ value: m.command, label: meta ? `${name} (${meta})` : name });
        }
        if (recOpts.length > 0) groups.push({ label: t('action.groupRecommended'), options: recOpts });
      }

      const cmdList = (manifest && Array.isArray(manifest.commandNames)) ? manifest.commandNames : [];
      const canonicalSet = new Set([...seen, ...cmdList]);
      const otherOpts = [];
      for (const cmd of cmdList) {
        if (seen.has(cmd)) continue;
        // Hide PascalCase alias (e.g. "Troubadour", "ArmsLength") if canonical mit.*/util.* already exists, unless currently selected.
        const cat = S.SKILL_CATALOG[cmd];
        const aliasTarget = cat && cat.aliasOf;
        if (aliasTarget && (canonicalSet.has(aliasTarget) || (aliasTarget === 'arms-length' && canonicalSet.has('util.anti_kb')) || (aliasTarget === 'surecast' && canonicalSet.has('util.anti_kb')))) {
          if (cmd !== currentValue) continue;
        }
        seen.add(cmd);
        const disp = S.getSkillDisplayName(cmd, 'command', profile);
        otherOpts.push({ value: cmd, label: disp !== cmd ? `${disp} [${cmd}]` : cmd });
      }
      if (otherOpts.length > 0) groups.push({ label: t('action.groupOther'), options: otherOpts });
    } else if (actionKind === 'mutation') {
      const list = (manifest && Array.isArray(manifest.mutationKeys)) ? manifest.mutationKeys : ['burst.off', 'burst.on', 'dots.off', 'dots.on', 'ban.clear'];
      const opts = [];
      for (const k of list) {
        if (seen.has(k)) continue;
        seen.add(k);
        const disp = S.getSkillDisplayName(k, 'mutation', profile);
        opts.push({ value: k, label: disp !== k ? `${disp} [${k}]` : k });
      }
      if (opts.length > 0) groups.push({ label: t('action.groupMutations'), options: opts });
    } else if (actionKind === 'hotkey') {
      const list = (manifest && Array.isArray(manifest.hotkeyKeys)) ? manifest.hotkeyKeys : [];
      const opts = [];
      for (const k of list) {
        if (seen.has(k)) continue;
        seen.add(k);
        const disp = S.getSkillDisplayName(k, 'hotkey', profile);
        opts.push({ value: k, label: disp !== k ? `${disp} [${k}]` : k });
      }
      if (opts.length > 0) groups.push({ label: t('action.groupHotkeys'), options: opts });
    } else if (actionKind === 'script') {
      const list = getScriptEntriesList();
      const opts = list.map(k => ({ value: k, label: k }));
      if (opts.length > 0) groups.push({ label: t('action.groupScripts'), options: opts });
    }

    const hasKnownCurrent = currentValue && seen.has(currentValue);
    return { groups, isKnownCurrent: !currentValue || hasKnownCurrent };
  };
})();
