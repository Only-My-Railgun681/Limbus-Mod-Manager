using System.Collections.Generic;
namespace Lmm {
public partial class Manager {
    // Pinned LCJE input only. Bind the reviewed indices to stable IDs and skill levels.
    const string ReviewedIndices="9f48ffc2da894ab24a1d1c35b5b6baaf2276cc4908662b590aaf0d3e3f9018b6";
    static readonly Dictionary<string,string> IndexBindings=new Dictionary<string,string>{
        {"BattleSpeechBubbleDlg.json|dataList[490].dlg","battle_special_10115_9|0"},
        {"BattleSpeechBubbleDlg.json|dataList[487].dlg","battle_special_10115_6|0"},
        {"BattleSpeechBubbleDlg.json|dataList[484].dlg","battle_special_10115_3|0"},
        {"BattleSpeechBubbleDlg.json|dataList[481].dlg","battle_s3_10115_1_6|0"},
        {"BattleSpeechBubbleDlg.json|dataList[494].dlg","battle_special_10115_13|0"},
        {"BattleSpeechBubbleDlg.json|dataList[495].dlg","battle_special_10115_14-1|0"},
        {"BattleSpeechBubbleDlg.json|dataList[496].dlg","battle_special_10115_14-2|0"},
        {"BattleSpeechBubbleDlg.json|dataList[497].dlg","battle_special_10115_15-1|0"},
        {"BattleSpeechBubbleDlg.json|dataList[498].dlg","battle_special_10115_15-2|0"},
        {"BattleSpeechBubbleDlg.json|dataList[499].dlg","battle_special_10115_16-1|0"},
        {"BattleSpeechBubbleDlg.json|dataList[500].dlg","battle_special_10115_16-2|0"},
        {"BattleKeywords.json|dataList[458].name","BurningWoundYisangMask|0"},
        {"BattleKeywords.json|dataList[457].name","Shin_IndexFingerYisang|0"},
        {"Bufs.json|dataList[541].name","Shin_IndexFingerYisang|0"},
        {"Bufs.json|dataList[542].name","BurningWoundYisangMask|0"},
        {"Skills_personality-01.json|dataList[42].levelList[2].name","1011502|4"},
        {"Skills_personality-01.json|dataList[43].levelList[1].name","1011503|4"},
        {"Skills_personality-01.json|dataList[41].levelList[2].name","1011501|4"},
        {"Voice_Yisang_KumoIndex_10115.json|dataList[14].dlg","battle_endcommand_10115_1|0"},
        {"Voice_Yisang_KumoIndex_10115.json|dataList[15].dlg","battle_enemy_break_10115_1|0"},
        {"Voice_Yisang_KumoIndex_10115.json|dataList[16].dlg","battle_break_10115_1|0"},
        {"Voice_Yisang_KumoIndex_10115.json|dataList[17].dlg","battle_kill_10115_1|0"},
        {"Voice_Yisang_KumoIndex_10115.json|dataList[19].dlg","choice_success_p_10115_2|0"},
        {"Voice_Yisang_KumoIndex_10115.json|dataList[1].dlg","lobby_morning_10115_1|0"},
        {"Voice_Yisang_KumoIndex_10115.json|dataList[2].dlg","lobby_noon_10115_1|0"},
        {"Voice_Yisang_KumoIndex_10115.json|dataList[3].dlg","lobby_night_10115_1|0"},
        {"Voice_Yisang_KumoIndex_10115.json|dataList[4].dlg","smalltalk_10115_1|0"},
        {"Voice_Yisang_KumoIndex_10115.json|dataList[5].dlg","smalltalk_10115_2|0"},
        {"Voice_Yisang_KumoIndex_10115.json|dataList[6].dlg","smalltalk_10115_3|0"},
        {"Voice_Yisang_KumoIndex_10115.json|dataList[7].dlg","smalltalk_10115_4|0"},
        {"Voice_Yisang_KumoIndex_10115.json|dataList[8].dlg","smalltalk_10115_5|0"},
        {"Voice_Yisang_KumoIndex_10115.json|dataList[9].dlg","neglect_10115_1|0"},
        {"Voice_Yisang_KumoIndex_10115.json|dataList[11].dlg","formation_10115_1|0"},
        {"Voice_Yisang_KumoIndex_10115.json|dataList[12].dlg","battleentry_10115_1|0"},
        {"Voice_Yisang_KumoIndex_10115.json|dataList[20].dlg","choice_fail_n_10115_1|0"},
        {"Voice_Yisang_KumoIndex_10115.json|dataList[21].dlg","battle_clear_10115_1|0"},
        {"Voice_Yisang_KumoIndex_10115.json|dataList[22].dlg","battle_clear_ex_10115_1|0"},
        {"Voice_Yisang_KumoIndex_10115.json|dataList[23].dlg","battle_defeat_10115_1|0"},
        {"Voice_Yisang_KumoIndex_10115.json|dataList[10].dlg","gacksung_10115_1|0"},
        {"Voice_Yisang_KumoIndex_10115.json|dataList[13].dlg","battle_select_10115_1|0"},
    };
}
}
