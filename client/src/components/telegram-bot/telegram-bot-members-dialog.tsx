import {useMemo, useState} from "react";
import {useQueryClient} from "@tanstack/react-query";
import {toast} from "sonner";
import {
    AlertCircle,
    Copy,
    Loader2,
    Pencil,
    Plus,
    RefreshCw,
    Trash2,
    Users,
} from "lucide-react";
import type {
    TelegramBotMemberResponse,
    TelegramBotResponse,
} from "@/api/endpoints/tgPosterAPI.schemas.ts";
import {
    getGetApiV1TelegramBotBotIdMembersQueryKey,
    useDeleteApiV1TelegramBotBotIdMembersId,
    useGetApiV1TelegramBotBotIdMembers,
    usePostApiV1TelegramBotBotIdMembersIdRegenerateInvite,
    usePutApiV1TelegramBotBotIdMembersId,
} from "@/api/endpoints/telegram-bot-member/telegram-bot-member.ts";
import {getGetApiV1TelegramBotQueryKey} from "@/api/endpoints/telegram-bot/telegram-bot.ts";
import {useGetApiV1Schedule} from "@/api/endpoints/schedule/schedule.ts";
import {
    Dialog,
    DialogContent,
    DialogDescription,
    DialogHeader,
    DialogTitle,
} from "@/components/ui/dialog.tsx";
import {
    AlertDialog,
    AlertDialogAction,
    AlertDialogCancel,
    AlertDialogContent,
    AlertDialogDescription,
    AlertDialogFooter,
    AlertDialogHeader,
    AlertDialogTitle,
} from "@/components/ui/alert-dialog.tsx";
import {Button} from "@/components/ui/button.tsx";
import {Badge} from "@/components/ui/badge.tsx";
import {Switch} from "@/components/ui/switch.tsx";
import {Skeleton} from "@/components/ui/skeleton.tsx";
import {ScrollArea} from "@/components/ui/scroll-area.tsx";
import {
    MEMBER_STATUS_META,
    REPOST_POOL_ACCESS_LABELS,
    ROLE_PRESET_LABELS,
} from "@/components/telegram-bot/bot-member-permissions.ts";
import {TelegramBotMemberFormDialog} from "@/components/telegram-bot/telegram-bot-member-form-dialog.tsx";

interface TelegramBotMembersDialogProps {
    bot: TelegramBotResponse | null;
    open: boolean;
    onOpenChange: (open: boolean) => void;
}

export function TelegramBotMembersDialog({
    bot,
    open,
    onOpenChange,
}: TelegramBotMembersDialogProps) {
    const queryClient = useQueryClient();
    const botId = bot?.id ?? "";

    const {data: membersData, isLoading, error} = useGetApiV1TelegramBotBotIdMembers(botId, {
        query: {enabled: open && Boolean(botId)},
    });
    const {data: schedulesData} = useGetApiV1Schedule({
        query: {enabled: open && Boolean(botId)},
    });

    const botSchedules = useMemo(
        () => (schedulesData?.items ?? []).filter((s) => s.telegramBotId === botId),
        [schedulesData?.items, botId],
    );

    const [formOpen, setFormOpen] = useState(false);
    const [editingMember, setEditingMember] = useState<TelegramBotMemberResponse | null>(null);
    const [memberToDelete, setMemberToDelete] = useState<TelegramBotMemberResponse | null>(null);
    const [memberToRebind, setMemberToRebind] = useState<TelegramBotMemberResponse | null>(null);

    const {mutate: toggleActive, isPending: isToggling} = usePutApiV1TelegramBotBotIdMembersId({
        mutation: {
            onSuccess: (updated) => {
                toast.success(updated.isActive ? "Доступ участника включён" : "Доступ участника приостановлен");
                queryClient.invalidateQueries({queryKey: getGetApiV1TelegramBotBotIdMembersQueryKey(botId)});
            },
            onError: (err) => {
                toast.error("Не удалось изменить статус", {
                    description: err.title || "Попробуйте ещё раз",
                });
            },
        },
    });

    const {mutate: regenerateInvite, isPending: isRegenerating} =
        usePostApiV1TelegramBotBotIdMembersIdRegenerateInvite({
            mutation: {
                onSuccess: (updated) => {
                    toast.success("Новая ссылка-приглашение создана");
                    setMemberToRebind(null);
                    queryClient.invalidateQueries({queryKey: getGetApiV1TelegramBotBotIdMembersQueryKey(botId)});
                    if (updated.inviteUrl) {
                        navigator.clipboard.writeText(updated.inviteUrl).then(
                            () => toast.info("Ссылка скопирована в буфер обмена"),
                            () => undefined,
                        );
                    }
                },
                onError: (err) => {
                    toast.error("Не удалось перевыпустить ссылку", {
                        description: err.title || "Попробуйте ещё раз",
                    });
                },
            },
        });

    const {mutate: deleteMember, isPending: isDeleting} = useDeleteApiV1TelegramBotBotIdMembersId({
        mutation: {
            onSuccess: () => {
                toast.success("Участник удалён");
                setMemberToDelete(null);
                queryClient.invalidateQueries({queryKey: getGetApiV1TelegramBotBotIdMembersQueryKey(botId)});
                queryClient.invalidateQueries({queryKey: getGetApiV1TelegramBotQueryKey()});
            },
            onError: (err) => {
                toast.error("Не удалось удалить участника", {
                    description: err.title || "Попробуйте ещё раз",
                });
            },
        },
    });

    if (!bot) {
        return null;
    }

    const members = membersData?.items ?? [];

    const handleCopyLink = (url: string) => {
        navigator.clipboard.writeText(url).then(
            () => toast.success("Ссылка скопирована"),
            () => toast.error("Не удалось скопировать ссылку"),
        );
    };

    const handleQuickToggle = (member: TelegramBotMemberResponse, nextActive: boolean) => {
        toggleActive({
            botId: bot.id,
            id: member.id,
            data: {
                displayName: member.displayName,
                isActive: nextActive,
                repostPoolAccess: member.repostPoolAccess,
                schedules: member.schedules.map((s) => ({
                    scheduleId: s.scheduleId,
                    canAddPosts: s.canAddPosts,
                    requireModeration: s.requireModeration,
                    canEditPostContent: s.canEditPostContent,
                    canEditPostTime: s.canEditPostTime,
                    canDeletePosts: s.canDeletePosts,
                    canApprovePosts: s.canApprovePosts,
                    canPublishNow: s.canPublishNow,
                    canManageScheduleGrid: s.canManageScheduleGrid,
                    canManageChannelSettings: s.canManageChannelSettings,
                })),
            },
        });
    };

    return (
        <>
            <Dialog open={open} onOpenChange={onOpenChange}>
                <DialogContent className="max-w-3xl max-h-[85vh] flex flex-col">
                    <DialogHeader>
                        <div className="flex items-center justify-between gap-2 pr-6">
                            <div className="space-y-1">
                                <DialogTitle className="flex items-center gap-2">
                                    <Users className="h-5 w-5 text-primary"/>
                                    Участники бота {bot.name}
                                </DialogTitle>
                                <DialogDescription>
                                    Приглашайте редакторов в Telegram-бота и управляйте их правами по каждому расписанию
                                </DialogDescription>
                            </div>
                            <Button
                                size="sm"
                                onClick={() => {
                                    setEditingMember(null);
                                    setFormOpen(true);
                                }}
                            >
                                <Plus className="h-4 w-4 mr-1.5"/>
                                Добавить
                            </Button>
                        </div>
                    </DialogHeader>

                    <ScrollArea className="flex-1 pr-3 -mr-3">
                        {isLoading ? (
                            <div className="space-y-3 py-2">
                                {[0, 1].map((idx) => (
                                    <div key={idx} className="rounded-lg border p-4 space-y-2">
                                        <Skeleton className="h-5 w-48"/>
                                        <Skeleton className="h-4 w-72"/>
                                    </div>
                                ))}
                            </div>
                        ) : error ? (
                            <div className="flex items-center gap-2 text-destructive bg-destructive/10 p-4 rounded-lg">
                                <AlertCircle className="h-5 w-5"/>
                                <span>Не удалось загрузить список участников</span>
                            </div>
                        ) : members.length === 0 ? (
                            <div className="text-center py-10 space-y-3">
                                <Users className="h-10 w-10 text-muted-foreground mx-auto"/>
                                <div className="space-y-1">
                                    <p className="font-medium">Участников пока нет</p>
                                    <p className="text-sm text-muted-foreground">
                                        Создайте одноразовую ссылку-приглашение или добавьте пользователя по Telegram ID
                                    </p>
                                </div>
                                <Button
                                    size="sm"
                                    onClick={() => {
                                        setEditingMember(null);
                                        setFormOpen(true);
                                    }}
                                >
                                    <Plus className="h-4 w-4 mr-1.5"/>
                                    Добавить первого участника
                                </Button>
                            </div>
                        ) : (
                            <div className="space-y-3 py-1">
                                {members.map((member) => {
                                    const statusMeta = MEMBER_STATUS_META[member.status];
                                    return (
                                        <div key={member.id} className="rounded-lg border p-4 space-y-3">
                                            <div className="flex items-start justify-between gap-3 flex-wrap">
                                                <div className="space-y-1 min-w-0">
                                                    <div className="flex items-center gap-2 flex-wrap">
                                                        <span className="font-semibold text-sm">{member.displayName}</span>
                                                        <Badge variant={statusMeta.variant} className="text-xs">
                                                            {statusMeta.label}
                                                        </Badge>
                                                    </div>
                                                    <div className="text-xs text-muted-foreground flex items-center gap-2 flex-wrap">
                                                        {member.chatId ? (
                                                            <>
                                                                {member.telegramUsername && (
                                                                    <span>@{member.telegramUsername}</span>
                                                                )}
                                                                {member.telegramFirstName && (
                                                                    <span>{member.telegramFirstName}</span>
                                                                )}
                                                                <span className="font-mono">ID: {member.chatId}</span>
                                                            </>
                                                        ) : (
                                                            <span>Telegram ещё не подключён</span>
                                                        )}
                                                        <span>· Посев: {REPOST_POOL_ACCESS_LABELS[member.repostPoolAccess]}</span>
                                                    </div>
                                                </div>

                                                <div className="flex items-center gap-2">
                                                    <div className="flex items-center gap-1.5 mr-1">
                                                        <span className="text-xs text-muted-foreground">Доступ</span>
                                                        <Switch
                                                            checked={member.isActive}
                                                            disabled={isToggling}
                                                            onCheckedChange={(checked) =>
                                                                handleQuickToggle(member, checked)
                                                            }
                                                        />
                                                    </div>
                                                    <Button
                                                        variant="outline"
                                                        size="sm"
                                                        onClick={() => {
                                                            setEditingMember(member);
                                                            setFormOpen(true);
                                                        }}
                                                    >
                                                        <Pencil className="h-3.5 w-3.5 mr-1.5"/>
                                                        Права
                                                    </Button>
                                                    <Button
                                                        variant="ghost"
                                                        size="icon"
                                                        className="h-8 w-8 text-destructive hover:text-destructive"
                                                        onClick={() => setMemberToDelete(member)}
                                                    >
                                                        <Trash2 className="h-4 w-4"/>
                                                    </Button>
                                                </div>
                                            </div>

                                            {member.inviteUrl && (
                                                <div className="flex items-center gap-2 rounded-md bg-muted/60 px-3 py-2 text-xs">
                                                    <span className="font-mono truncate flex-1">{member.inviteUrl}</span>
                                                    <Button
                                                        type="button"
                                                        variant="ghost"
                                                        size="sm"
                                                        className="h-7 px-2"
                                                        onClick={() => handleCopyLink(member.inviteUrl!)}
                                                    >
                                                        <Copy className="h-3.5 w-3.5 mr-1"/>
                                                        Копировать
                                                    </Button>
                                                    <Button
                                                        type="button"
                                                        variant="ghost"
                                                        size="sm"
                                                        className="h-7 px-2"
                                                        disabled={isRegenerating}
                                                        onClick={() =>
                                                            regenerateInvite({
                                                                botId: bot.id,
                                                                id: member.id,
                                                                data: {resetTelegramBinding: false},
                                                            })
                                                        }
                                                    >
                                                        <RefreshCw className="h-3.5 w-3.5 mr-1"/>
                                                        Обновить
                                                    </Button>
                                                </div>
                                            )}

                                            {!member.inviteUrl && (
                                                <div className="flex items-center justify-end">
                                                    <Button
                                                        type="button"
                                                        variant="ghost"
                                                        size="sm"
                                                        className="h-7 text-xs text-muted-foreground"
                                                        disabled={isRegenerating}
                                                        onClick={() => {
                                                            if (member.chatId) {
                                                                setMemberToRebind(member);
                                                            } else {
                                                                regenerateInvite({
                                                                    botId: bot.id,
                                                                    id: member.id,
                                                                    data: {resetTelegramBinding: false},
                                                                });
                                                            }
                                                        }}
                                                    >
                                                        <RefreshCw className="h-3.5 w-3.5 mr-1"/>
                                                        {member.chatId
                                                            ? "Перепривязать Telegram по новой ссылке"
                                                            : "Выпустить новую ссылку"}
                                                    </Button>
                                                </div>
                                            )}

                                            <div className="flex flex-wrap gap-1.5">
                                                {member.schedules.length === 0 ? (
                                                    <span className="text-xs text-muted-foreground">
                                                        Нет выданных расписаний
                                                    </span>
                                                ) : (
                                                    member.schedules.map((sch) => (
                                                        <Badge key={sch.scheduleId} variant="secondary" className="text-xs font-normal">
                                                            {sch.scheduleName}: {ROLE_PRESET_LABELS[sch.preset]}
                                                        </Badge>
                                                    ))
                                                )}
                                            </div>
                                        </div>
                                    );
                                })}
                            </div>
                        )}
                    </ScrollArea>
                </DialogContent>
            </Dialog>

            <TelegramBotMemberFormDialog
                bot={bot}
                schedules={botSchedules}
                member={editingMember}
                open={formOpen}
                onOpenChange={setFormOpen}
            />

            <AlertDialog open={Boolean(memberToDelete)} onOpenChange={() => !isDeleting && setMemberToDelete(null)}>
                <AlertDialogContent>
                    <AlertDialogHeader>
                        <AlertDialogTitle>Удалить участника?</AlertDialogTitle>
                        <AlertDialogDescription>
                            Участник <strong>{memberToDelete?.displayName}</strong> полностью потеряет доступ к боту,
                            а его неиспользованная инвайт-ссылка станет недействительной.
                        </AlertDialogDescription>
                    </AlertDialogHeader>
                    <AlertDialogFooter>
                        <AlertDialogCancel disabled={isDeleting}>Отмена</AlertDialogCancel>
                        <AlertDialogAction
                            disabled={isDeleting}
                            className="bg-destructive text-destructive-foreground hover:bg-destructive/90"
                            onClick={() => {
                                if (memberToDelete) {
                                    deleteMember({botId: bot.id, id: memberToDelete.id});
                                }
                            }}
                        >
                            {isDeleting && <Loader2 className="mr-2 h-4 w-4 animate-spin"/>}
                            Удалить
                        </AlertDialogAction>
                    </AlertDialogFooter>
                </AlertDialogContent>
            </AlertDialog>

            <AlertDialog open={Boolean(memberToRebind)} onOpenChange={() => !isRegenerating && setMemberToRebind(null)}>
                <AlertDialogContent>
                    <AlertDialogHeader>
                        <AlertDialogTitle>Перепривязать Telegram-аккаунт?</AlertDialogTitle>
                        <AlertDialogDescription>
                            Текущий Telegram-аккаунт участника <strong>{memberToRebind?.displayName}</strong> сразу потеряет
                            доступ, а взамен будет создана новая одноразовая ссылка-приглашение. Настройки прав сохранятся.
                        </AlertDialogDescription>
                    </AlertDialogHeader>
                    <AlertDialogFooter>
                        <AlertDialogCancel disabled={isRegenerating}>Отмена</AlertDialogCancel>
                        <AlertDialogAction
                            disabled={isRegenerating}
                            onClick={() => {
                                if (memberToRebind) {
                                    regenerateInvite({
                                        botId: bot.id,
                                        id: memberToRebind.id,
                                        data: {resetTelegramBinding: true},
                                    });
                                }
                            }}
                        >
                            {isRegenerating && <Loader2 className="mr-2 h-4 w-4 animate-spin"/>}
                            Сбросить и создать ссылку
                        </AlertDialogAction>
                    </AlertDialogFooter>
                </AlertDialogContent>
            </AlertDialog>
        </>
    );
}
