import {useEffect, useMemo, useState} from "react";
import {useForm} from "react-hook-form";
import {zodResolver} from "@hookform/resolvers/zod";
import {z} from "zod";
import {useQueryClient} from "@tanstack/react-query";
import {toast} from "sonner";
import {Check, Copy, Hash, Link2, Loader2, ShieldCheck} from "lucide-react";
import {
    BotRepostPoolAccess,
    type ScheduleResponse,
    type TelegramBotMemberResponse,
    type TelegramBotMemberScheduleRequest,
    type TelegramBotResponse,
} from "@/api/endpoints/tgPosterAPI.schemas.ts";
import {
    getGetApiV1TelegramBotBotIdMembersQueryKey,
    usePostApiV1TelegramBotBotIdMembers,
    usePutApiV1TelegramBotBotIdMembersId,
} from "@/api/endpoints/telegram-bot-member/telegram-bot-member.ts";
import {getGetApiV1TelegramBotQueryKey} from "@/api/endpoints/telegram-bot/telegram-bot.ts";
import {
    Dialog,
    DialogContent,
    DialogDescription,
    DialogFooter,
    DialogHeader,
    DialogTitle,
} from "@/components/ui/dialog.tsx";
import {Button} from "@/components/ui/button.tsx";
import {Input} from "@/components/ui/input.tsx";
import {Label} from "@/components/ui/label.tsx";
import {Switch} from "@/components/ui/switch.tsx";
import {Checkbox} from "@/components/ui/checkbox.tsx";
import {Badge} from "@/components/ui/badge.tsx";
import {
    Select,
    SelectContent,
    SelectItem,
    SelectTrigger,
    SelectValue,
} from "@/components/ui/select.tsx";
import {ScrollArea} from "@/components/ui/scroll-area.tsx";
import {Separator} from "@/components/ui/separator.tsx";
import {Tabs, TabsList, TabsTrigger} from "@/components/ui/tabs.tsx";
import {
    detectPreset,
    normalizePermissions,
    PERMISSION_FLAGS,
    PERMISSION_GROUPS,
    REPOST_POOL_ACCESS_OPTIONS,
    ROLE_PRESET_FLAGS,
    ROLE_PRESET_LABELS,
    ROLE_PRESET_OPTIONS,
    type SchedulePermissionFlagKey,
    type SchedulePermissionsFlags,
} from "@/components/telegram-bot/bot-member-permissions.ts";

const memberFormSchema = z
    .object({
        displayName: z
            .string()
            .trim()
            .min(1, "Укажите имя или заметку об участнике")
            .max(100, "Максимум 100 символов"),
        addMode: z.enum(["invite", "telegramId"]),
        chatIdText: z.string().trim(),
        isActive: z.boolean(),
        repostPoolAccess: z.enum(["None", "View", "Contribute", "Manage"]),
    })
    .superRefine((data, ctx) => {
        if (data.addMode === "telegramId") {
            if (!/^\d+$/.test(data.chatIdText)) {
                ctx.addIssue({
                    code: z.ZodIssueCode.custom,
                    path: ["chatIdText"],
                    message: "Введите положительный числовой Telegram ID",
                });
                return;
            }
            const parsed = Number(data.chatIdText);
            if (!Number.isSafeInteger(parsed) || parsed <= 0) {
                ctx.addIssue({
                    code: z.ZodIssueCode.custom,
                    path: ["chatIdText"],
                    message: "Некорректный Telegram ID",
                });
            }
        }
    });

type MemberFormValues = z.infer<typeof memberFormSchema>;

interface TelegramBotMemberFormDialogProps {
    bot: TelegramBotResponse;
    schedules: ScheduleResponse[];
    member: TelegramBotMemberResponse | null;
    open: boolean;
    onOpenChange: (open: boolean) => void;
}

export function TelegramBotMemberFormDialog({
    bot,
    schedules,
    member,
    open,
    onOpenChange,
}: TelegramBotMemberFormDialogProps) {
    const queryClient = useQueryClient();
    const isEdit = member !== null;

    const [selectedSchedules, setSelectedSchedules] = useState<Record<string, SchedulePermissionsFlags>>({});
    const [createdInviteMember, setCreatedInviteMember] = useState<TelegramBotMemberResponse | null>(null);
    const [copied, setCopied] = useState(false);

    const form = useForm<MemberFormValues>({
        resolver: zodResolver(memberFormSchema),
        defaultValues: {
            displayName: "",
            addMode: "invite",
            chatIdText: "",
            isActive: true,
            repostPoolAccess: BotRepostPoolAccess.None,
        },
    });

    const addMode = form.watch("addMode");
    const isActiveValue = form.watch("isActive");
    const repostPoolAccessValue = form.watch("repostPoolAccess");

    useEffect(() => {
        if (!open) {
            return;
        }
        setCreatedInviteMember(null);
        setCopied(false);

        if (member) {
            form.reset({
                displayName: member.displayName,
                addMode: "invite",
                chatIdText: member.chatId ? String(member.chatId) : "",
                isActive: member.isActive,
                repostPoolAccess: member.repostPoolAccess,
            });
            const initialMap: Record<string, SchedulePermissionsFlags> = {};
            for (const sch of member.schedules) {
                initialMap[sch.scheduleId] = normalizePermissions({
                    canAddPosts: sch.canAddPosts,
                    requireModeration: sch.requireModeration,
                    canEditPostContent: sch.canEditPostContent,
                    canEditPostTime: sch.canEditPostTime,
                    canDeletePosts: sch.canDeletePosts,
                    canApprovePosts: sch.canApprovePosts,
                    canPublishNow: sch.canPublishNow,
                    canManageScheduleGrid: sch.canManageScheduleGrid,
                    canManageChannelSettings: sch.canManageChannelSettings,
                });
            }
            setSelectedSchedules(initialMap);
        } else {
            form.reset({
                displayName: "",
                addMode: "invite",
                chatIdText: "",
                isActive: true,
                repostPoolAccess: BotRepostPoolAccess.None,
            });
            setSelectedSchedules({});
        }
    }, [open, member, form]);

    const sortedSchedules = useMemo(
        () => [...schedules].sort((a, b) => a.name.localeCompare(b.name, "ru")),
        [schedules],
    );

    const {mutate: createMember, isPending: isCreating} = usePostApiV1TelegramBotBotIdMembers({
        mutation: {
            onSuccess: (created) => {
                queryClient.invalidateQueries({queryKey: getGetApiV1TelegramBotBotIdMembersQueryKey(bot.id)});
                queryClient.invalidateQueries({queryKey: getGetApiV1TelegramBotQueryKey()});
                if (created.inviteUrl) {
                    toast.success("Приглашение создано");
                    setCreatedInviteMember(created);
                } else {
                    toast.success("Участник добавлен");
                    onOpenChange(false);
                }
            },
            onError: (error) => {
                toast.error("Не удалось добавить участника", {
                    description: error.title || "Проверьте заполненные поля",
                });
            },
        },
    });

    const {mutate: updateMember, isPending: isUpdating} = usePutApiV1TelegramBotBotIdMembersId({
        mutation: {
            onSuccess: () => {
                toast.success("Права участника сохранены");
                queryClient.invalidateQueries({queryKey: getGetApiV1TelegramBotBotIdMembersQueryKey(bot.id)});
                onOpenChange(false);
            },
            onError: (error) => {
                toast.error("Не удалось сохранить права", {
                    description: error.title || "Попробуйте ещё раз",
                });
            },
        },
    });

    const isPending = isCreating || isUpdating;

    const toggleScheduleAccess = (scheduleId: string, enabled: boolean) => {
        setSelectedSchedules((prev) => {
            if (!enabled) {
                const next = {...prev};
                delete next[scheduleId];
                return next;
            }
            return {
                ...prev,
                [scheduleId]: {...ROLE_PRESET_FLAGS.Viewer},
            };
        });
    };

    const applyPresetToSchedule = (
        scheduleId: string,
        preset: keyof typeof ROLE_PRESET_FLAGS,
    ) => {
        setSelectedSchedules((prev) => ({
            ...prev,
            [scheduleId]: {...ROLE_PRESET_FLAGS[preset]},
        }));
    };

    const toggleFlag = (scheduleId: string, key: SchedulePermissionFlagKey, checked: boolean) => {
        setSelectedSchedules((prev) => {
            const current = prev[scheduleId];
            if (!current) {
                return prev;
            }
            let updated: SchedulePermissionsFlags = {...current, [key]: checked};
            if (key === "requireModeration" && checked) {
                updated = {...updated, canAddPosts: true};
            }
            return {
                ...prev,
                [scheduleId]: normalizePermissions(updated),
            };
        });
    };

    const onSubmit = form.handleSubmit((values) => {
        const schedulePayload: TelegramBotMemberScheduleRequest[] = Object.entries(selectedSchedules).map(
            ([scheduleId, flags]) => ({
                scheduleId,
                ...normalizePermissions(flags),
            }),
        );

        if (isEdit && member) {
            updateMember({
                botId: bot.id,
                id: member.id,
                data: {
                    displayName: values.displayName.trim(),
                    isActive: values.isActive,
                    repostPoolAccess: values.repostPoolAccess,
                    schedules: schedulePayload,
                },
            });
            return;
        }

        createMember({
            botId: bot.id,
            data: {
                displayName: values.displayName.trim(),
                chatId: values.addMode === "telegramId" ? Number(values.chatIdText) : null,
                repostPoolAccess: values.repostPoolAccess,
                schedules: schedulePayload,
            },
        });
    });

    const handleCopyInvite = () => {
        if (!createdInviteMember?.inviteUrl) {
            return;
        }
        navigator.clipboard.writeText(createdInviteMember.inviteUrl).then(
            () => {
                setCopied(true);
                toast.success("Ссылка скопирована");
                setTimeout(() => setCopied(false), 2000);
            },
            () => toast.error("Не удалось скопировать ссылку"),
        );
    };

    return (
        <Dialog open={open} onOpenChange={onOpenChange}>
            <DialogContent className="max-w-2xl max-h-[90vh] flex flex-col">
                {createdInviteMember?.inviteUrl ? (
                    <>
                        <DialogHeader>
                            <DialogTitle>Одноразовая ссылка готова</DialogTitle>
                            <DialogDescription>
                                Отправьте ссылку участнику <strong>{createdInviteMember.displayName}</strong>.
                                После нажатия «Запустить» в Telegram ссылка сгорит, а доступ откроется автоматически.
                            </DialogDescription>
                        </DialogHeader>
                        <div className="space-y-3 py-2">
                            <div className="flex items-center gap-2">
                                <Input readOnly value={createdInviteMember.inviteUrl} className="font-mono text-xs"/>
                                <Button type="button" variant="outline" onClick={handleCopyInvite} className="shrink-0">
                                    {copied ? <Check className="h-4 w-4 mr-1.5"/> : <Copy className="h-4 w-4 mr-1.5"/>}
                                    {copied ? "Скопировано" : "Копировать"}
                                </Button>
                            </div>
                            <p className="text-xs text-muted-foreground">
                                Ссылка действует 7 дней. При необходимости её всегда можно перевыпустить в списке участников.
                            </p>
                        </div>
                        <DialogFooter>
                            <Button type="button" onClick={() => onOpenChange(false)}>
                                Готово
                            </Button>
                        </DialogFooter>
                    </>
                ) : (
                    <>
                        <DialogHeader>
                            <DialogTitle className="flex items-center gap-2">
                                <ShieldCheck className="h-5 w-5 text-primary"/>
                                {isEdit ? `Права участника: ${member.displayName}` : "Добавить участника бота"}
                            </DialogTitle>
                            <DialogDescription>
                                Настройте доступные каналы (расписания) и точные права действий для участника бота{" "}
                                <strong>{bot.name}</strong>.
                            </DialogDescription>
                        </DialogHeader>

                        <form onSubmit={onSubmit} className="flex flex-col flex-1 min-h-0 gap-4">
                            <ScrollArea className="flex-1 pr-3 -mr-3">
                                <div className="space-y-5 py-1">
                                    {!isEdit && (
                                        <div className="space-y-2">
                                            <Label>Способ добавления</Label>
                                            <Tabs
                                                value={addMode}
                                                onValueChange={(value) =>
                                                    form.setValue("addMode", value as "invite" | "telegramId", {
                                                        shouldValidate: true,
                                                    })
                                                }
                                            >
                                                <TabsList className="grid w-full grid-cols-2">
                                                    <TabsTrigger value="invite" className="gap-1.5">
                                                        <Link2 className="h-3.5 w-3.5"/>
                                                        Одноразовая ссылка
                                                    </TabsTrigger>
                                                    <TabsTrigger value="telegramId" className="gap-1.5">
                                                        <Hash className="h-3.5 w-3.5"/>
                                                        По Telegram ID
                                                    </TabsTrigger>
                                                </TabsList>
                                            </Tabs>
                                        </div>
                                    )}

                                    <div className="grid gap-4 sm:grid-cols-2">
                                        <div className="space-y-2">
                                            <Label htmlFor="member-display-name">Имя или заметка</Label>
                                            <Input
                                                id="member-display-name"
                                                placeholder="Например, Аня — контент-менеджер"
                                                {...form.register("displayName")}
                                            />
                                            {form.formState.errors.displayName && (
                                                <p className="text-xs text-destructive">
                                                    {form.formState.errors.displayName.message}
                                                </p>
                                            )}
                                        </div>

                                        {!isEdit && addMode === "telegramId" ? (
                                            <div className="space-y-2">
                                                <Label htmlFor="member-chat-id">Числовой Telegram ID</Label>
                                                <Input
                                                    id="member-chat-id"
                                                    inputMode="numeric"
                                                    placeholder="Например, 123456789"
                                                    {...form.register("chatIdText")}
                                                />
                                                {form.formState.errors.chatIdText && (
                                                    <p className="text-xs text-destructive">
                                                        {form.formState.errors.chatIdText.message}
                                                    </p>
                                                )}
                                            </div>
                                        ) : (
                                            <div className="space-y-2">
                                                <Label>Доступ к разделу «Посев»</Label>
                                                <Select
                                                    value={repostPoolAccessValue}
                                                    onValueChange={(val) =>
                                                        form.setValue("repostPoolAccess", val as BotRepostPoolAccess)
                                                    }
                                                >
                                                    <SelectTrigger>
                                                        <SelectValue/>
                                                    </SelectTrigger>
                                                    <SelectContent>
                                                        {REPOST_POOL_ACCESS_OPTIONS.map((opt) => (
                                                            <SelectItem key={opt.value} value={opt.value}>
                                                                {opt.label}
                                                            </SelectItem>
                                                        ))}
                                                    </SelectContent>
                                                </Select>
                                            </div>
                                        )}
                                    </div>

                                    {!isEdit && addMode === "telegramId" && (
                                        <div className="space-y-2">
                                            <Label>Доступ к разделу «Посев»</Label>
                                            <Select
                                                value={repostPoolAccessValue}
                                                onValueChange={(val) =>
                                                    form.setValue("repostPoolAccess", val as BotRepostPoolAccess)
                                                }
                                            >
                                                <SelectTrigger>
                                                    <SelectValue/>
                                                </SelectTrigger>
                                                <SelectContent>
                                                    {REPOST_POOL_ACCESS_OPTIONS.map((opt) => (
                                                        <SelectItem key={opt.value} value={opt.value}>
                                                            {opt.label}
                                                        </SelectItem>
                                                    ))}
                                                </SelectContent>
                                            </Select>
                                        </div>
                                    )}

                                    {isEdit && (
                                        <div className="flex items-center justify-between rounded-lg border p-3">
                                            <div className="space-y-0.5">
                                                <Label htmlFor="member-active-switch">Доступ активен</Label>
                                                <p className="text-xs text-muted-foreground">
                                                    Выключите, чтобы мгновенно приостановить доступ без потери настроек прав
                                                </p>
                                            </div>
                                            <Switch
                                                id="member-active-switch"
                                                checked={isActiveValue}
                                                onCheckedChange={(checked) => form.setValue("isActive", checked)}
                                            />
                                        </div>
                                    )}

                                    <Separator/>

                                    <div className="space-y-3">
                                        <div className="flex items-center justify-between">
                                            <div>
                                                <h4 className="text-sm font-semibold">Доступные расписания и права</h4>
                                                <p className="text-xs text-muted-foreground">
                                                    Включите нужные каналы бота, выберите пресет или настройте отдельные флаги
                                                </p>
                                            </div>
                                            <Badge variant="secondary">
                                                {Object.keys(selectedSchedules).length} / {sortedSchedules.length}
                                            </Badge>
                                        </div>

                                        {sortedSchedules.length === 0 ? (
                                            <div className="rounded-lg border border-dashed p-4 text-center text-sm text-muted-foreground">
                                                К этому боту ещё не привязано ни одного расписания.
                                            </div>
                                        ) : (
                                            <div className="space-y-3">
                                                {sortedSchedules.map((schedule) => {
                                                    const flags = selectedSchedules[schedule.id];
                                                    const enabled = Boolean(flags);
                                                    const activePreset = flags ? detectPreset(flags) : null;

                                                    return (
                                                        <div
                                                            key={schedule.id}
                                                            className="rounded-lg border p-3 space-y-3"
                                                        >
                                                            <div className="flex items-center justify-between gap-3">
                                                                <div className="min-w-0">
                                                                    <div className="flex items-center gap-2 flex-wrap">
                                                                        <span className="font-medium text-sm truncate">
                                                                            {schedule.name}
                                                                        </span>
                                                                        <span className="text-xs text-muted-foreground font-mono">
                                                                            {schedule.channelName}
                                                                        </span>
                                                                        {activePreset && (
                                                                            <Badge variant="outline" className="text-xs">
                                                                                {ROLE_PRESET_LABELS[activePreset]}
                                                                            </Badge>
                                                                        )}
                                                                    </div>
                                                                </div>
                                                                <Switch
                                                                    checked={enabled}
                                                                    onCheckedChange={(checked) =>
                                                                        toggleScheduleAccess(schedule.id, checked)
                                                                    }
                                                                />
                                                            </div>

                                                            {flags && (
                                                                <div className="space-y-3 pt-2 border-t">
                                                                    <div className="flex flex-wrap gap-1.5">
                                                                        {ROLE_PRESET_OPTIONS.map((preset) => (
                                                                            <Button
                                                                                key={preset.value}
                                                                                type="button"
                                                                                size="sm"
                                                                                variant={
                                                                                    activePreset === preset.value
                                                                                        ? "default"
                                                                                        : "outline"
                                                                                }
                                                                                className="h-7 text-xs px-2.5"
                                                                                onClick={() =>
                                                                                    applyPresetToSchedule(
                                                                                        schedule.id,
                                                                                        preset.value,
                                                                                    )
                                                                                }
                                                                            >
                                                                                {preset.label}
                                                                            </Button>
                                                                        ))}
                                                                    </div>

                                                                    <div className="space-y-3">
                                                                        {PERMISSION_GROUPS.map((group) => (
                                                                            <div key={group.id} className="space-y-1.5">
                                                                                <div className="text-xs font-medium text-muted-foreground">
                                                                                    {group.title}
                                                                                </div>
                                                                                <div className="grid gap-2 sm:grid-cols-2">
                                                                                    {PERMISSION_FLAGS.filter(
                                                                                        (f) => f.group === group.id,
                                                                                    ).map((flag) => {
                                                                                        const checkboxId = `${schedule.id}-${flag.key}`;
                                                                                        const isDisabled =
                                                                                            flag.key === "requireModeration" &&
                                                                                            !flags.canAddPosts;
                                                                                        return (
                                                                                            <label
                                                                                                key={flag.key}
                                                                                                htmlFor={checkboxId}
                                                                                                className={`flex items-start gap-2 rounded-md border p-2 text-xs cursor-pointer transition-colors ${
                                                                                                    isDisabled
                                                                                                        ? "opacity-50 cursor-not-allowed"
                                                                                                        : "hover:bg-muted/50"
                                                                                                }`}
                                                                                            >
                                                                                                <Checkbox
                                                                                                    id={checkboxId}
                                                                                                    checked={flags[flag.key]}
                                                                                                    disabled={isDisabled}
                                                                                                    onCheckedChange={(checked) =>
                                                                                                        toggleFlag(
                                                                                                            schedule.id,
                                                                                                            flag.key,
                                                                                                            checked === true,
                                                                                                        )
                                                                                                    }
                                                                                                    className="mt-0.5"
                                                                                                />
                                                                                                <div className="space-y-0.5 leading-tight">
                                                                                                    <div className="font-medium text-foreground">
                                                                                                        {flag.label}
                                                                                                    </div>
                                                                                                    <div className="text-[11px] text-muted-foreground">
                                                                                                        {flag.description}
                                                                                                    </div>
                                                                                                </div>
                                                                                            </label>
                                                                                        );
                                                                                    })}
                                                                                </div>
                                                                            </div>
                                                                        ))}
                                                                    </div>
                                                                </div>
                                                            )}
                                                        </div>
                                                    );
                                                })}
                                            </div>
                                        )}
                                    </div>
                                </div>
                            </ScrollArea>

                            <DialogFooter className="pt-2 border-t">
                                <Button
                                    type="button"
                                    variant="outline"
                                    onClick={() => onOpenChange(false)}
                                    disabled={isPending}
                                >
                                    Отмена
                                </Button>
                                <Button type="submit" disabled={isPending}>
                                    {isPending && <Loader2 className="mr-2 h-4 w-4 animate-spin"/>}
                                    {isEdit
                                        ? "Сохранить права"
                                        : addMode === "invite"
                                            ? "Создать ссылку"
                                            : "Добавить участника"}
                                </Button>
                            </DialogFooter>
                        </form>
                    </>
                )}
            </DialogContent>
        </Dialog>
    );
}
