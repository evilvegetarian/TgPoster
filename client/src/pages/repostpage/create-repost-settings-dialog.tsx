import {useState} from "react";
import {useForm, useWatch} from "react-hook-form";
import {zodResolver} from "@hookform/resolvers/zod";
import {z} from "zod";
import {Loader2, Plus} from "lucide-react";
import {toast} from "sonner";
import {useQueryClient} from "@tanstack/react-query";
import {Button} from "@/components/ui/button";
import {
    Dialog,
    DialogContent,
    DialogDescription,
    DialogFooter,
    DialogHeader,
    DialogTitle,
    DialogTrigger,
} from "@/components/ui/dialog";
import {
    Form,
    FormControl,
    FormDescription,
    FormField,
    FormItem,
    FormLabel,
    FormMessage,
} from "@/components/ui/form";
import {Input} from "@/components/ui/input";
import {
    Select,
    SelectContent,
    SelectItem,
    SelectTrigger,
    SelectValue,
} from "@/components/ui/select";
import {
    getGetApiV1RepostSettingsQueryKey,
    usePostApiV1RepostSettings,
} from "@/api/endpoints/repost/repost.ts";
import {RepostSourceMode} from "@/api/endpoints/tgPosterAPI.schemas.ts";
import {useGetApiV1Schedule} from "@/api/endpoints/schedule/schedule.ts";
import {useGetApiV1TelegramSession} from "@/api/endpoints/telegram-session/telegram-session.ts";
import {REPOST_SOURCE_MODE_LABELS} from "@/pages/repostpage/repost-randomness-fields.tsx";

const NO_SCHEDULE = "__none__";

const createRepostSettingsSchema = z.object({
    scheduleId: z.string(),
    name: z.string().max(200, "Максимум 200 символов"),
    sourceMode: z.nativeEnum(RepostSourceMode),
    telegramSessionId: z.string().min(1, "Выберите Telegram сессию"),
}).superRefine((data, ctx) => {
    const hasSchedule = data.scheduleId !== NO_SCHEDULE && data.scheduleId !== "";
    if (!hasSchedule && data.name.trim().length === 0) {
        ctx.addIssue({
            code: z.ZodIssueCode.custom,
            path: ["name"],
            message: "Укажите название кампании без канала",
        });
    }
});

type FormValues = z.infer<typeof createRepostSettingsSchema>;

export function CreateRepostSettingsDialog() {
    const [open, setOpen] = useState(false);
    const form = useForm<FormValues>({
        resolver: zodResolver(createRepostSettingsSchema),
        defaultValues: {
            scheduleId: NO_SCHEDULE,
            name: "",
            sourceMode: RepostSourceMode.MediaPoolOnly,
            telegramSessionId: "",
        },
    });
    const selectedSchedule = useWatch({control: form.control, name: "scheduleId"});
    const hasSchedule = selectedSchedule !== NO_SCHEDULE && selectedSchedule !== "";

    const queryClient = useQueryClient();
    const {data: schedulesData, isLoading: schedulesLoading} = useGetApiV1Schedule();
    const schedules = schedulesData?.items ?? [];

    const {data: sessionsData, isLoading: sessionsLoading} = useGetApiV1TelegramSession();
    const sessions = sessionsData?.items ?? [];

    const {mutate: createSettings, isPending} = usePostApiV1RepostSettings({
        mutation: {
            onSuccess: () => {
                toast.success("Кампания создана", {
                    description: "Теперь можно добавить чаты и медиа в пул",
                });
                form.reset();
                setOpen(false);
                void queryClient.invalidateQueries({queryKey: getGetApiV1RepostSettingsQueryKey()});
            },
            onError: (error) => {
                toast.error("Ошибка создания кампании", {
                    description: error.title || "Не удалось создать настройки репоста",
                });
            },
        },
    });

    function onSubmit(values: FormValues) {
        const scheduleId = values.scheduleId === NO_SCHEDULE || values.scheduleId === ""
            ? null
            : values.scheduleId;
        const sourceMode = scheduleId === null ? RepostSourceMode.MediaPoolOnly : values.sourceMode;

        createSettings({
            data: {
                scheduleId,
                name: values.name.trim() || null,
                sourceMode,
                telegramSessionId: values.telegramSessionId,
            },
        });
    }

    function handleOpenChange(isOpen: boolean) {
        if (!isOpen && !isPending) {
            form.reset();
        }
        setOpen(isOpen);
    }

    const isLoading = schedulesLoading || sessionsLoading;

    return (
        <Dialog open={open} onOpenChange={handleOpenChange}>
            <DialogTrigger asChild>
                <Button className="gap-2">
                    <Plus className="h-4 w-4"/>
                    Создать кампанию
                </Button>
            </DialogTrigger>
            <DialogContent className="sm:max-w-[520px]">
                <DialogHeader>
                    <DialogTitle>Создать кампанию репоста / посева</DialogTitle>
                    <DialogDescription>
                        Можно привязать расписание канала или работать только от собственного пула медиа
                    </DialogDescription>
                </DialogHeader>

                <Form {...form}>
                    <form onSubmit={form.handleSubmit(onSubmit)} className="space-y-4">
                        <FormField
                            control={form.control}
                            name="scheduleId"
                            render={({field}) => (
                                <FormItem>
                                    <FormLabel>Канал (расписание)</FormLabel>
                                    <Select
                                        value={field.value}
                                        onValueChange={(value) => {
                                            field.onChange(value);
                                            if (value === NO_SCHEDULE) {
                                                form.setValue("sourceMode", RepostSourceMode.MediaPoolOnly);
                                            } else if (form.getValues("sourceMode") === RepostSourceMode.MediaPoolOnly) {
                                                form.setValue("sourceMode", RepostSourceMode.ScheduleOnly);
                                            }
                                        }}
                                        disabled={isLoading || isPending}
                                    >
                                        <FormControl>
                                            <SelectTrigger>
                                                <SelectValue placeholder={isLoading ? "Загрузка..." : "Выберите расписание"}/>
                                            </SelectTrigger>
                                        </FormControl>
                                        <SelectContent>
                                            <SelectItem value={NO_SCHEDULE}>Без канала — только пул медиа</SelectItem>
                                            {schedules.map((schedule) => (
                                                <SelectItem key={schedule.id} value={schedule.id}>
                                                    {schedule.name}
                                                </SelectItem>
                                            ))}
                                        </SelectContent>
                                    </Select>
                                    <FormDescription>
                                        Необязательно, если рассылаете только отдельные медиа из пула
                                    </FormDescription>
                                    <FormMessage/>
                                </FormItem>
                            )}
                        />

                        <FormField
                            control={controlOrForm(form)}
                            name="name"
                            render={({field}) => (
                                <FormItem>
                                    <FormLabel>{hasSchedule ? "Название кампании" : "Название кампании *"}</FormLabel>
                                    <FormControl>
                                        <Input
                                            placeholder={hasSchedule ? "Оставьте пустым, чтобы взять имя канала" : "Например: Посев по городским чатам"}
                                            {...field}
                                            disabled={isPending}
                                        />
                                    </FormControl>
                                    <FormMessage/>
                                </FormItem>
                            )}
                        />

                        <FormField
                            control={form.control}
                            name="sourceMode"
                            render={({field}) => (
                                <FormItem>
                                    <FormLabel>Источник контента</FormLabel>
                                    <Select
                                        value={hasSchedule ? field.value : RepostSourceMode.MediaPoolOnly}
                                        onValueChange={(value) => field.onChange(value as RepostSourceMode)}
                                        disabled={isPending || !hasSchedule}
                                    >
                                        <FormControl>
                                            <SelectTrigger>
                                                <SelectValue/>
                                            </SelectTrigger>
                                        </FormControl>
                                        <SelectContent>
                                            {hasSchedule && (
                                                <SelectItem value={RepostSourceMode.ScheduleOnly}>
                                                    {REPOST_SOURCE_MODE_LABELS.ScheduleOnly}
                                                </SelectItem>
                                            )}
                                            <SelectItem value={RepostSourceMode.MediaPoolOnly}>
                                                {REPOST_SOURCE_MODE_LABELS.MediaPoolOnly}
                                            </SelectItem>
                                            {hasSchedule && (
                                                <SelectItem value={RepostSourceMode.Mixed}>
                                                    {REPOST_SOURCE_MODE_LABELS.Mixed}
                                                </SelectItem>
                                            )}
                                        </SelectContent>
                                    </Select>
                                    <FormMessage/>
                                </FormItem>
                            )}
                        />

                        <FormField
                            control={form.control}
                            name="telegramSessionId"
                            render={({field}) => (
                                <FormItem>
                                    <FormLabel>Telegram сессия *</FormLabel>
                                    <Select
                                        value={field.value}
                                        onValueChange={field.onChange}
                                        disabled={isLoading || isPending}
                                    >
                                        <FormControl>
                                            <SelectTrigger>
                                                <SelectValue placeholder={isLoading ? "Загрузка..." : "Выберите сессию"}/>
                                            </SelectTrigger>
                                        </FormControl>
                                        <SelectContent>
                                            {sessions.length === 0 ? (
                                                <SelectItem value="empty" disabled>
                                                    Нет активных сессий
                                                </SelectItem>
                                            ) : (
                                                sessions.map((session) => (
                                                    <SelectItem key={session.id} value={session.id!}>
                                                        {session.name || session.phoneNumber || session.id}
                                                    </SelectItem>
                                                ))
                                            )}
                                        </SelectContent>
                                    </Select>
                                    <FormDescription>
                                        Аккаунт Telegram, через который будут отправляться сообщения
                                    </FormDescription>
                                    <FormMessage/>
                                </FormItem>
                            )}
                        />

                        <DialogFooter>
                            <Button
                                type="button"
                                variant="outline"
                                onClick={() => handleOpenChange(false)}
                                disabled={isPending}
                            >
                                Отмена
                            </Button>
                            <Button type="submit" disabled={isPending || isLoading}>
                                {isPending ? (
                                    <>
                                        <Loader2 className="mr-2 h-4 w-4 animate-spin"/>
                                        Создание...
                                    </>
                                ) : (
                                    "Создать"
                                )}
                            </Button>
                        </DialogFooter>
                    </form>
                </Form>
            </DialogContent>
        </Dialog>
    );
}

function controlOrForm(form: ReturnType<typeof useForm<FormValues>>) {
    return form.control;
}
