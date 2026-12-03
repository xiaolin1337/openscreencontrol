using System;
using System.Diagnostics;
using Shared.Enums;
using Shared.Models;
using Shared.Utilities;
using StudentAgent.Views;

namespace StudentAgent.Services;

public class CommandHandler
{
	public event Action<NoticeMessage>? OnNoticeReceived;

	public event Action<LockScreenMessage>? OnLockScreen;

	public event Action<UnlockScreenMessage>? OnUnlockScreen;

	public event Action<StartClassMessage>? OnClassStarted;

	public event Action<EndClassMessage>? OnClassEnded;

	public event Action? OnExitApproved;

	public event Action<string>? OnExitDenied;

	public event Action<BlackScreenMessage>? OnBlackScreen;

	public event Action<ScreenCaptureRequest>? OnScreenCaptureRequest;

	public event Action? OnSilenceOn;

	public event Action? OnSilenceOff;

	public event Action? OnDisableUsb;

	public event Action? OnEnableUsb;

	public event Action? OnDisableHealthCheck;

	public event Action? OnEnableHealthCheck;

	public event Action<DisconnectShutdownConfigMessage>? OnDisconnectShutdownConfig;

	public event Action<ProcessBlacklistMessage>? OnProcessBlacklist;

	public event Action<ProcessControlMessage>? OnProcessControl;

	public event Action<RandomCallMessage>? OnRandomCall;

	public event Action<RollCallCollectStartMessage>? OnRollCallCollectStart;

	public event Action<RollCallCollectRejectMessage>? OnRollCallCollectReject;

	public event Action<RollCallCollectEndMessage>? OnRollCallCollectEnd;

	public event Action<ChatMessageModel>? OnChatMessage;

	public event Action<FileCollectRequestMessage>? OnFileCollectRequest;

	public event Action<FileSubmitAckMessage>? OnFileSubmitAck;

	public event Action<FileSubmitMessage>? OnFileReceived;

	public event Action<ShutdownMessage>? OnShutdown;

	public event Action<RebootMessage>? OnReboot;

	public event Action<OpenAppMessage>? OnOpenApp;

	public event Action<CloseAppMessage>? OnCloseApp;

	public event Action<ScreenBroadcastStartMessage>? OnBroadcastStart;

	public event Action<ScreenBroadcastStopMessage>? OnBroadcastStop;

	public event Action<StudentDemoStartMessage>? OnStudentDemoStart;

	public event Action<StudentDemoStopMessage>? OnStudentDemoStop;

	public event Action<ScreenBroadcastFrameMessage>? OnBroadcastFrame;

	public event Action<FileRelayAssignMessage>? OnFileRelayAssign;

	public event Action<ForbiddenWordsUpdateMessage>? OnForbiddenWordsUpdate;

	public event Action<HeartbeatAckMessage>? OnHeartbeatAckReceived;

	public event Action<PerformanceRequestMessage>? OnPerformanceRequest;

	public event Action<PrivateChatMessage>? OnPrivateChatMessage;

	public event Action<GroupAssignMessage>? OnGroupAssign;

	public event Action<GroupCreateMessage>? OnGroupCreated;

	public event Action<HandRaiseAckMessage>? OnHandRaiseAck;

	public event Action<BroadcastStatusResponseMessage>? OnBroadcastStatusResponse;

	public event Action<StudentIdReportMessage>? OnStudentIdReportRequest;

	public event Action<BroadcastWindowModeMessage>? OnBroadcastWindowMode;

	public event Action<BroadcastPauseMessage>? OnBroadcastPause;

	public event Action<BroadcastDisplayModeMessage>? OnBroadcastDisplayMode;

	public event Action<BroadcastFixedSizeMessage>? OnBroadcastFixedSize;

	public event Action<BroadcastPermissionMessage>? OnBroadcastPermission;

	public event Action<NameAssignmentMessage>? OnNameAssignment;

	public event Action<FileChunkMessage>? OnFileChunkReceived;

	public event Action<RemoteControlInputMessage>? OnRemoteControlInput;

	public event Action? OnRemoteControlStart;

	public event Action? OnRemoteControlStop;

	public event Action<ScoreUpdateMessage>? OnScoreUpdate;

	public event Action<StudentHistoryScoreResponseMessage>? OnStudentHistoryScoreResponse;

	public event Action<UninstallAuthorizeMessage>? OnUninstallAuthorize;

	public event Action<IdleChallengeMessage>? OnIdleChallenge;

	public event Action<AttentionCheckMessage>? OnAttentionCheck;

	public event Action<NetworkControlConfigMessage>? OnNetworkControlConfig;

	public event Action<NetworkAdapterLockMessage>? OnNetworkAdapterLock;

	public event Action<SetDnsMessage>? OnSetDns;

	public event Action<NetworkGatewayControlMessage>? OnNetworkGatewayControl;

	public event Action<NetworkAdapterPolicyMessage>? OnNetworkAdapterPolicy;

	public event Action<QuizCheckControlMessage>? OnQuizCheckControl;

	public event Action<DiagnosticRequestMessage>? OnDiagnosticRequest;

	public event Action<LeaveResponseMessage>? OnLeaveResponse;

	public event Action<LeaveControlMessage>? OnLeaveControl;

	public event Action<P2PChunkRequestMessage>? OnP2PChunkRequest;

	public event Action<ChatHistorySyncMessage>? OnChatHistorySync;

	public event Action<ClassStatusResponseMessage>? OnClassStatusResponse;

	public event Action<ClassStatusQueryMessage>? OnClassStatusQuery;

	public event Action<ScreenDrawBroadcastMessage>? OnScreenDrawBroadcast;

	public void RaiseClassStarted(StartClassMessage m)
	{
		this.OnClassStarted?.Invoke(m);
	}

	public void RaiseClassEnded(EndClassMessage m)
	{
		this.OnClassEnded?.Invoke(m);
	}

	public void HandleMessage(BaseMessage message)
	{
		try
		{
			switch (message.Type)
			{
			case CommandType.SendNotice:
				if (message is NoticeMessage noticeMessage)
				{
					SimpleLogger.Info("收到通知: " + noticeMessage.Title + " - " + noticeMessage.Content);
					this.OnNoticeReceived?.Invoke(noticeMessage);
				}
				break;
			case CommandType.LockScreen:
				if (message is LockScreenMessage lockScreenMessage)
				{
					SimpleLogger.Info("收到锁屏命令: " + lockScreenMessage.TeacherName);
					this.OnLockScreen?.Invoke(lockScreenMessage);
				}
				break;
			case CommandType.UnlockScreen:
				if (message is UnlockScreenMessage obj13)
				{
					SimpleLogger.Info("收到解锁命令");
					this.OnUnlockScreen?.Invoke(obj13);
				}
				break;
			case CommandType.BlackScreen:
				if (message is BlackScreenMessage obj2)
				{
					SimpleLogger.Info("收到黑屏命令");
					this.OnBlackScreen?.Invoke(obj2);
				}
				break;
			case CommandType.OpenUrl:
				if (message is OpenUrlMessage openUrlMessage)
				{
					if (string.Equals(openUrlMessage.Action, "close", StringComparison.OrdinalIgnoreCase))
					{
						SimpleLogger.Info("收到教师端收回随堂练习/考试命令: QuizId=" + openUrlMessage.QuizId);
						HtmlQuizWindow.CloseQuiz(openUrlMessage.QuizId);
					}
					else if (!string.IsNullOrWhiteSpace(openUrlMessage.HtmlContent) || openUrlMessage.IsExamMode || !string.IsNullOrWhiteSpace(openUrlMessage.QuizId))
					{
						SimpleLogger.Info($"收到下发随堂练习/考试: {openUrlMessage.WindowTitle ?? (openUrlMessage.IsExamMode ? "在线考试" : "随堂练习")} (QuizId={openUrlMessage.QuizId}, ExamMode={openUrlMessage.IsExamMode})");
						HtmlQuizWindow.OpenOrActivate(openUrlMessage);
					}
					else if (!string.IsNullOrWhiteSpace(openUrlMessage.Url))
					{
						SimpleLogger.Info("收到打开普通网址: " + openUrlMessage.Url);
						OpenUrl(openUrlMessage.Url);
					}
				}
				break;
			case CommandType.OpenApp:
				if (message is OpenAppMessage openAppMessage)
				{
					SimpleLogger.Info("收到打开程序: " + openAppMessage.AppPath);
					this.OnOpenApp?.Invoke(openAppMessage);
				}
				break;
			case CommandType.CloseApp:
				if (message is CloseAppMessage closeAppMessage)
				{
					SimpleLogger.Info($"收到关闭程序: {closeAppMessage.ProcessName} (ForceKill: {closeAppMessage.ForceKill})");
					this.OnCloseApp?.Invoke(closeAppMessage);
				}
				break;
			case CommandType.StartClass:
				if (message is StartClassMessage startClassMessage)
				{
					SimpleLogger.Info("课堂开始: " + startClassMessage.CourseName);
					this.OnClassStarted?.Invoke(startClassMessage);
				}
				break;
			case CommandType.EndClass:
				if (message is EndClassMessage obj14)
				{
					SimpleLogger.Info("课堂结束");
					this.OnClassEnded?.Invoke(obj14);
				}
				break;
			case CommandType.ExitApproved:
				SimpleLogger.Info("退出申请已批准");
				this.OnExitApproved?.Invoke();
				break;
			case CommandType.ExitDenied:
				if (message is ExitDeniedMessage exitDeniedMessage)
				{
					SimpleLogger.Info("退出申请被拒绝: " + exitDeniedMessage.Reason);
					this.OnExitDenied?.Invoke(exitDeniedMessage.Reason);
				}
				break;
			case CommandType.ScreenCaptureRequest:
				if (message is ScreenCaptureRequest obj8)
				{
					SimpleLogger.Debug("收到屏幕截图请求");
					this.OnScreenCaptureRequest?.Invoke(obj8);
				}
				break;
			case CommandType.SilenceOn:
				SimpleLogger.Info("收到静默开启命令");
				this.OnSilenceOn?.Invoke();
				break;
			case CommandType.SilenceOff:
				SimpleLogger.Info("收到静默关闭命令");
				this.OnSilenceOff?.Invoke();
				break;
			case CommandType.DisableUsb:
				SimpleLogger.Info("收到禁用USB命令");
				this.OnDisableUsb?.Invoke();
				break;
			case CommandType.EnableUsb:
				SimpleLogger.Info("收到启用USB命令");
				this.OnEnableUsb?.Invoke();
				break;
			case CommandType.DisableHealthCheck:
				SimpleLogger.Info("收到取消掉线关机命令");
				this.OnDisableHealthCheck?.Invoke();
				break;
			case CommandType.EnableHealthCheck:
				SimpleLogger.Info("收到还原掉线关机命令");
				this.OnEnableHealthCheck?.Invoke();
				break;
			case CommandType.DisconnectShutdownConfig:
				if (message is DisconnectShutdownConfigMessage disconnectShutdownConfigMessage)
				{
					SimpleLogger.Info($"收到连接掉线关机配置: Enabled={disconnectShutdownConfigMessage.Enabled}, Shutdown={disconnectShutdownConfigMessage.ShutdownMinutes}min, Warning={disconnectShutdownConfigMessage.WarningMinutes}min");
					this.OnDisconnectShutdownConfig?.Invoke(disconnectShutdownConfigMessage);
				}
				break;
			case CommandType.ProcessBlacklist:
				if (message is ProcessBlacklistMessage processBlacklistMessage)
				{
					SimpleLogger.Info("收到进程黑名单: " + string.Join(", ", processBlacklistMessage.BlockedProcesses));
					this.OnProcessBlacklist?.Invoke(processBlacklistMessage);
				}
				break;
			case CommandType.ProcessControl:
				if (message is ProcessControlMessage obj7)
				{
					SimpleLogger.Info("收到终止最顶层窗口命令");
					this.OnProcessControl?.Invoke(obj7);
				}
				break;
			case CommandType.RandomCall:
				if (message is RandomCallMessage randomCallMessage)
				{
					SimpleLogger.Info("收到随机点名: " + randomCallMessage.TargetStudentName);
					this.OnRandomCall?.Invoke(randomCallMessage);
				}
				break;
			case CommandType.ChatMessage:
				if (message is ChatMessageModel chatMessageModel)
				{
					SimpleLogger.Info("收到聊天消息: " + chatMessageModel.SenderName + ": " + chatMessageModel.Content);
					this.OnChatMessage?.Invoke(chatMessageModel);
				}
				break;
			case CommandType.ChatHistorySync:
				if (message is ChatHistorySyncMessage chatHistorySyncMessage)
				{
					SimpleLogger.Info($"收到广播聊天历史同步: {chatHistorySyncMessage.Entries.Count} 条");
					this.OnChatHistorySync?.Invoke(chatHistorySyncMessage);
				}
				break;
			case CommandType.FileCollectRequest:
				if (message is FileCollectRequestMessage fileCollectRequestMessage)
				{
					SimpleLogger.Info("收到作业收集请求: " + fileCollectRequestMessage.Title);
					this.OnFileCollectRequest?.Invoke(fileCollectRequestMessage);
				}
				break;
			case CommandType.FileSubmitAck:
				if (message is FileSubmitAckMessage fileSubmitAckMessage)
				{
					SimpleLogger.Info($"收到作业提交应答: Success={fileSubmitAckMessage.Success}, File={fileSubmitAckMessage.FileName}, Msg={fileSubmitAckMessage.Message}");
					this.OnFileSubmitAck?.Invoke(fileSubmitAckMessage);
				}
				break;
			case CommandType.FilePrepare:
				if (message is FileSubmitMessage fileSubmitMessage)
				{
					SimpleLogger.Info("收到教师分发文件: " + fileSubmitMessage.FileName);
					this.OnFileReceived?.Invoke(fileSubmitMessage);
				}
				break;
			case CommandType.FileChunk:
				if (message is FileChunkMessage fileChunkMessage)
				{
					SimpleLogger.Debug($"收到文件分块: {fileChunkMessage.FileName} [{fileChunkMessage.ChunkIndex + 1}/{fileChunkMessage.TotalChunks}]");
					this.OnFileChunkReceived?.Invoke(fileChunkMessage);
				}
				break;
			case CommandType.Shutdown:
				if (message is ShutdownMessage shutdownMessage)
				{
					SimpleLogger.Info($"收到关机命令: 延迟{shutdownMessage.DelaySeconds}秒");
					this.OnShutdown?.Invoke(shutdownMessage);
				}
				break;
			case CommandType.RemoteControlInput:
				if (message is RemoteControlInputMessage obj10)
				{
					this.OnRemoteControlInput?.Invoke(obj10);
				}
				break;
			case CommandType.RemoteControlStart:
				SimpleLogger.Info("收到远程控制开始");
				this.OnRemoteControlStart?.Invoke();
				break;
			case CommandType.RemoteControlStop:
				SimpleLogger.Info("收到远程控制停止");
				this.OnRemoteControlStop?.Invoke();
				break;
			case CommandType.Reboot:
				if (message is RebootMessage rebootMessage)
				{
					SimpleLogger.Info($"收到重启命令: 延迟{rebootMessage.DelaySeconds}秒");
					this.OnReboot?.Invoke(rebootMessage);
				}
				break;
			case CommandType.HeartbeatAck:
				if (message is HeartbeatAckMessage obj4)
				{
					this.OnHeartbeatAckReceived?.Invoke(obj4);
				}
				break;
			case CommandType.ScreenBroadcastStart:
				if (message is ScreenBroadcastStartMessage obj17)
				{
					SimpleLogger.Info("收到屏幕广播开始");
					this.OnBroadcastStart?.Invoke(obj17);
				}
				break;
			case CommandType.ScreenBroadcastStop:
				if (message is ScreenBroadcastStopMessage obj15)
				{
					SimpleLogger.Info("收到屏幕广播停止");
					this.OnBroadcastStop?.Invoke(obj15);
				}
				break;
			case CommandType.StudentDemoStart:
				if (message is StudentDemoStartMessage studentDemoStartMessage)
				{
					SimpleLogger.Info($"收到学生演示启动指令: {studentDemoStartMessage.PresenterStudentName} ({studentDemoStartMessage.PresenterStudentId})");
					this.OnStudentDemoStart?.Invoke(studentDemoStartMessage);
				}
				break;
			case CommandType.StudentDemoStop:
				if (message is StudentDemoStopMessage studentDemoStopMessage)
				{
					SimpleLogger.Info("收到学生演示停止指令: " + studentDemoStopMessage.Reason);
					this.OnStudentDemoStop?.Invoke(studentDemoStopMessage);
				}
				break;
			case CommandType.ScreenBroadcastFrame:
				if (message is ScreenBroadcastFrameMessage obj12)
				{
					this.OnBroadcastFrame?.Invoke(obj12);
				}
				break;
			case CommandType.BroadcastWindowMode:
				if (message is BroadcastWindowModeMessage broadcastWindowModeMessage)
				{
					SimpleLogger.Info($"收到广播窗口模式切换: IsWindowMode={broadcastWindowModeMessage.IsWindowMode}");
					this.OnBroadcastWindowMode?.Invoke(broadcastWindowModeMessage);
				}
				break;
			case CommandType.BroadcastPause:
				if (message is BroadcastPauseMessage broadcastPauseMessage)
				{
					SimpleLogger.Info($"收到广播暂停状态: IsPaused={broadcastPauseMessage.IsPaused}");
					this.OnBroadcastPause?.Invoke(broadcastPauseMessage);
				}
				break;
			case CommandType.BroadcastDisplayMode:
				if (message is BroadcastDisplayModeMessage broadcastDisplayModeMessage)
				{
					SimpleLogger.Info($"收到广播显示模式: {broadcastDisplayModeMessage.DisplayMode}");
					this.OnBroadcastDisplayMode?.Invoke(broadcastDisplayModeMessage);
				}
				break;
			case CommandType.BroadcastFixedSize:
				if (message is BroadcastFixedSizeMessage broadcastFixedSizeMessage)
				{
					SimpleLogger.Info($"收到广播窗口固定大小: IsFixed={broadcastFixedSizeMessage.IsFixedSize}");
					this.OnBroadcastFixedSize?.Invoke(broadcastFixedSizeMessage);
				}
				break;
			case CommandType.BroadcastPermission:
				if (message is BroadcastPermissionMessage broadcastPermissionMessage)
				{
					SimpleLogger.Info($"收到广播权限控制: 录屏={broadcastPermissionMessage.AllowStudentRecord}, 避让={broadcastPermissionMessage.AllowStudentYield}");
					this.OnBroadcastPermission?.Invoke(broadcastPermissionMessage);
				}
				break;
			case CommandType.FileRelayAssign:
				if (message is FileRelayAssignMessage fileRelayAssignMessage)
				{
					SimpleLogger.Info("收到P2P文件中继任务: " + fileRelayAssignMessage.FileName);
					this.OnFileRelayAssign?.Invoke(fileRelayAssignMessage);
				}
				break;
			case CommandType.ForbiddenWordsUpdate:
				if (message is ForbiddenWordsUpdateMessage forbiddenWordsUpdateMessage)
				{
					SimpleLogger.Info($"收到违禁词更新: {forbiddenWordsUpdateMessage.ForbiddenWords.Count} 个词");
					this.OnForbiddenWordsUpdate?.Invoke(forbiddenWordsUpdateMessage);
				}
				break;
			case CommandType.PerformanceRequest:
				if (message is PerformanceRequestMessage obj9)
				{
					SimpleLogger.Info("收到性能请求");
					this.OnPerformanceRequest?.Invoke(obj9);
				}
				break;
			case CommandType.PrivateChatMessage:
				if (message is PrivateChatMessage privateChatMessage)
				{
					SimpleLogger.Info("收到私聊消息: " + privateChatMessage.SenderName);
					this.OnPrivateChatMessage?.Invoke(privateChatMessage);
				}
				break;
			case CommandType.GroupAssign:
				if (message is GroupAssignMessage groupAssignMessage)
				{
					SimpleLogger.Info("收到分组分配: " + groupAssignMessage.GroupName);
					this.OnGroupAssign?.Invoke(groupAssignMessage);
				}
				break;
			case CommandType.GroupCreate:
				if (message is GroupCreateMessage groupCreateMessage)
				{
					SimpleLogger.Info("收到分组创建通知: " + groupCreateMessage.GroupName);
					this.OnGroupCreated?.Invoke(groupCreateMessage);
				}
				break;
			case CommandType.BroadcastStatusResponse:
				if (message is BroadcastStatusResponseMessage broadcastStatusResponseMessage)
				{
					SimpleLogger.Info($"收到广播状态响应: IsBroadcasting={broadcastStatusResponseMessage.IsBroadcasting}");
					this.OnBroadcastStatusResponse?.Invoke(broadcastStatusResponseMessage);
				}
				break;
			case CommandType.StudentIdReport:
				if (message is StudentIdReportMessage { Token: "__REQUEST_STUDENT_ID__" } studentIdReportMessage)
				{
					SimpleLogger.Info("收到教师端学号请求");
					this.OnStudentIdReportRequest?.Invoke(studentIdReportMessage);
				}
				break;
			case CommandType.HandRaiseAck:
				if (message is HandRaiseAckMessage obj16)
				{
					SimpleLogger.Info("收到举手应答，重置举手状态");
					this.OnHandRaiseAck?.Invoke(obj16);
				}
				break;
			case CommandType.NameAssignment:
				if (message is NameAssignmentMessage nameAssignmentMessage)
				{
					SimpleLogger.Info("收到姓名下发: " + nameAssignmentMessage.AssignedName);
					this.OnNameAssignment?.Invoke(nameAssignmentMessage);
				}
				break;
			case CommandType.ScoreUpdate:
				if (message is ScoreUpdateMessage scoreUpdateMessage)
				{
					SimpleLogger.Info($"收到积分更新: {scoreUpdateMessage.CurrentScore} ({scoreUpdateMessage.Delta:+#;-#;0}) {scoreUpdateMessage.Reason}");
					this.OnScoreUpdate?.Invoke(scoreUpdateMessage);
				}
				break;
			case CommandType.StudentHistoryScoreResponse:
				if (message is StudentHistoryScoreResponseMessage studentHistoryScoreResponseMessage)
				{
					SimpleLogger.Info($"收到历史得分响应: 学号={studentHistoryScoreResponseMessage.StudentNumber}, 记录数={studentHistoryScoreResponseMessage.Records?.Count ?? 0}");
					this.OnStudentHistoryScoreResponse?.Invoke(studentHistoryScoreResponseMessage);
				}
				break;
			case CommandType.UninstallAuthorize:
				if (message is UninstallAuthorizeMessage uninstallAuthorizeMessage)
				{
					SimpleLogger.Info($"收到卸载授权: 教师={uninstallAuthorizeMessage.TeacherName}, 有效{uninstallAuthorizeMessage.ValidMinutes}分钟");
					this.OnUninstallAuthorize?.Invoke(uninstallAuthorizeMessage);
				}
				break;
			case CommandType.IdleChallenge:
				if (message is IdleChallengeMessage idleChallengeMessage)
				{
					SimpleLogger.Info("收到空闲验证码: " + idleChallengeMessage.Question);
					this.OnIdleChallenge?.Invoke(idleChallengeMessage);
				}
				break;
			case CommandType.AttentionCheck:
				if (message is AttentionCheckMessage attentionCheckMessage)
				{
					SimpleLogger.Info($"收到听课防挂机抽查: CheckId={attentionCheckMessage.CheckId}, 限时={attentionCheckMessage.TimeoutSeconds}s, +{attentionCheckMessage.RewardPoints}/-{attentionCheckMessage.PenaltyPoints}");
					this.OnAttentionCheck?.Invoke(attentionCheckMessage);
				}
				break;
			case CommandType.QuizCheckControl:
				if (message is QuizCheckControlMessage quizCheckControlMessage)
				{
					SimpleLogger.Info("收到随堂考试交卷检查控制指令: QuizId=" + quizCheckControlMessage.QuizId + ", Action=" + quizCheckControlMessage.Action);
					this.OnQuizCheckControl?.Invoke(quizCheckControlMessage);
				}
				break;
			case CommandType.NetworkControlConfig:
				if (message is NetworkControlConfigMessage networkControlConfigMessage)
				{
					SimpleLogger.Info($"收到网络管控配置: Enabled={networkControlConfigMessage.Enabled}, WhitelistMode={networkControlConfigMessage.IsWhitelistMode}, Apps={string.Join(",", networkControlConfigMessage.AppNames)}");
					this.OnNetworkControlConfig?.Invoke(networkControlConfigMessage);
				}
				break;
			case CommandType.NetworkAdapterLock:
				if (message is NetworkAdapterLockMessage networkAdapterLockMessage)
				{
					SimpleLogger.Info($"收到适配器锁定: Locked={networkAdapterLockMessage.Locked}");
					this.OnNetworkAdapterLock?.Invoke(networkAdapterLockMessage);
				}
				break;
			case CommandType.SetDns:
				if (message is SetDnsMessage setDnsMessage)
				{
					SimpleLogger.Info($"收到 DNS 设置: RestoreAuto={setDnsMessage.RestoreAuto}, Primary={setDnsMessage.PrimaryDns}");
					this.OnSetDns?.Invoke(setDnsMessage);
				}
				break;
			case CommandType.NetworkGatewayControl:
				if (message is NetworkGatewayControlMessage networkGatewayControlMessage)
				{
					SimpleLogger.Info($"收到断网指令: Disabled={networkGatewayControlMessage.Disabled}");
					this.OnNetworkGatewayControl?.Invoke(networkGatewayControlMessage);
				}
				break;
			case CommandType.NetworkAdapterPolicy:
				if (message is NetworkAdapterPolicyMessage networkAdapterPolicyMessage)
				{
					SimpleLogger.Info($"收到网卡策略指令: DisableWifi={networkAdapterPolicyMessage.DisableWifi}, KeepEthernetEnabled={networkAdapterPolicyMessage.KeepEthernetEnabled}");
					this.OnNetworkAdapterPolicy?.Invoke(networkAdapterPolicyMessage);
				}
				break;
			case CommandType.DiagnosticRequest:
				if (message is DiagnosticRequestMessage obj11)
				{
					SimpleLogger.Info("收到诊断请求");
					this.OnDiagnosticRequest?.Invoke(obj11);
				}
				break;
			case CommandType.LeaveResponse:
				if (message is LeaveResponseMessage leaveResponseMessage)
				{
					SimpleLogger.Info($"收到请假审批: RequestId={leaveResponseMessage.RequestId}, Approved={leaveResponseMessage.Approved}");
					this.OnLeaveResponse?.Invoke(leaveResponseMessage);
				}
				break;
			case CommandType.LeaveControl:
				if (message is LeaveControlMessage leaveControlMessage)
				{
					SimpleLogger.Info($"收到请假通道控制: IsAllowed={leaveControlMessage.IsAllowed}");
					this.OnLeaveControl?.Invoke(leaveControlMessage);
				}
				break;
			case CommandType.P2PChunkRequest:
				if (message is P2PChunkRequestMessage p2PChunkRequestMessage)
				{
					SimpleLogger.Info($"收到P2P分块请求: TransferId={p2PChunkRequestMessage.TransferId}, Chunks={p2PChunkRequestMessage.RequestedChunks.Count}, Source={p2PChunkRequestMessage.SourcePeer.IpAddress}:{p2PChunkRequestMessage.SourcePeer.Port}");
					this.OnP2PChunkRequest?.Invoke(p2PChunkRequestMessage);
				}
				break;
			case CommandType.ClassStatusResponse:
				if (message is ClassStatusResponseMessage classStatusResponseMessage)
				{
					SimpleLogger.Info($"收到课堂状态应答: IsInClass={classStatusResponseMessage.IsInClass}");
					this.OnClassStatusResponse?.Invoke(classStatusResponseMessage);
				}
				break;
			case CommandType.ClassStatusQuery:
				if (message is ClassStatusQueryMessage obj6)
				{
					this.OnClassStatusQuery?.Invoke(obj6);
				}
				break;
			case CommandType.RollCallCollectStart:
				if (message is RollCallCollectStartMessage obj5)
				{
					SimpleLogger.Info("收到开启点名号收集消息");
					this.OnRollCallCollectStart?.Invoke(obj5);
				}
				break;
			case CommandType.RollCallCollectReject:
				if (message is RollCallCollectRejectMessage rollCallCollectRejectMessage)
				{
					SimpleLogger.Info("收到点名号驳回消息: " + rollCallCollectRejectMessage.Reason);
					this.OnRollCallCollectReject?.Invoke(rollCallCollectRejectMessage);
				}
				break;
			case CommandType.RollCallCollectEnd:
				if (message is RollCallCollectEndMessage obj3)
				{
					SimpleLogger.Info("收到点名号收集结束消息");
					this.OnRollCallCollectEnd?.Invoke(obj3);
				}
				break;
			case CommandType.ScreenDrawBroadcast:
				if (message is ScreenDrawBroadcastMessage obj)
				{
					SimpleLogger.Info("收到屏幕画笔图片广播消息");
					this.OnScreenDrawBroadcast?.Invoke(obj);
				}
				break;
			case CommandType.QuizLeaderboardSync:
				if (message is QuizLeaderboardSyncMessage syncMsg)
				{
					HtmlQuizWindow.HandleLeaderboardSync(syncMsg);
				}
				break;
			default:
				SimpleLogger.Warn($"未处理的消息类型: {message.Type}");
				break;
			}
		}
		catch (Exception ex)
		{
			SimpleLogger.Error($"处理命令 {message.Type} 异常", ex);
		}
	}

	private void OpenUrl(string url)
	{
		try
		{
			if (!url.StartsWith("http://") && !url.StartsWith("https://"))
			{
				url = "https://" + url;
			}
			Process.Start(new ProcessStartInfo
			{
				FileName = url,
				UseShellExecute = true
			});
			SimpleLogger.Info("已打开网址: " + url);
		}
		catch (Exception ex)
		{
			SimpleLogger.Error("打开网址失败: " + url, ex);
		}
	}
}
