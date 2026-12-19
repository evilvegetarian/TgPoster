import {useEffect, useMemo, useState} from "react";
import {useQueryClient} from "@tanstack/react-query";
import {
    useGetApiV1OpenRouterSetting,
    usePatchApiV1OpenRouterSettingIdScheduleScheduleId
} from "@/api/endpoints/open-router-setting/open-router-setting.ts";
import {
    getGetApiV1PromptSettingIdQueryKey,
    useGetApiV1PromptSettingId,
    usePostApiV1PromptSetting,
    usePostApiV1PromptSettingGenerate,
    usePutApiV1PromptSettingId
} from "@/api/endpoints/prompt-setting/prompt-setting.ts";
import {getGetApiV1ScheduleQueryKey} from "@/api/endpoints/schedule/schedule.ts";
import {useGetApiV1TelegramSession} from "@/api/endpoints/telegram-session/telegram-session.ts";
import {useForm} from "react-hook-form";
import {zodResolver} from "@hookform/resolvers/zod";
import {toast} from "sonner";
import type {
    CreatePromptSettingRequest,
    EditPromptSettingRequest,
    PromptGenerationSource
} from "@/api/endpoints/tgPosterAPI.schemas.ts";
import {
    PromptGenerationSource as PromptSource,
    TelegramSessionStatus
} from "@/api/endpoints/tgPosterAPI.schemas.ts";
import {
    Dialog,
    DialogContent,
    DialogDescription,
    DialogFooter,
    DialogHeader,
    DialogTitle,
    DialogTrigger
} from "@/components/ui/dialog.tsx";
import {Button} from "@/components/ui/button.tsx";
import {Form, FormControl, FormField, FormItem, FormLabel, FormMessage} from "@/components/ui/form.tsx";
import {Select, SelectContent, SelectItem, SelectTrigger, SelectValue} from "@/components/ui/select.tsx";
import {Input} from "@/components/ui/input.tsx";
import {Label} from "@/components/ui/label.tsx";
import {Textarea} from "@/components/ui/textarea.tsx";
import {Card, CardContent, CardDescription, CardHeader, CardTitle} from "@/components/ui/card.tsx";
import {Loader2, Save, Sparkles} from "lucide-react";
import z from "zod";

const formSchema = z.object({
    topic: z.string().max(2000, "Максимум 2000 символов"),
    video: z.string().max(5000, "Максимум 5000 символов"),
    photo: z.string().max(5000, "Максимум 5000 символов"),
    text: z.string().max(5000, "Максимум 5000 символов"),
    scheduleId: z.string().min(1),
});

type FormValues = z.infer<typeof formSchema>;

export function EditIiComponent({
                                    scheduleId,
                                    openRouterId,
                                    promptId
                                }: {
    scheduleId: string;
    openRouterId: string | null | undefined;
    promptId: string | null | undefined;
}) {
    const queryClient = useQueryClient();
    const [open, setOpen] = useState(false);

    const [newOpenRouter, setNewOpenRouter] = useState<string | undefined>(
        openRouterId || undefined
    );
    const [genSource, setGenSource] = useState<PromptGenerationSource>(PromptSource.TopicOnly);
    const [genChannel, setGenChannel] = useState("");
    const [genSessionId, setGenSessionId] = useState<string>("");
    const [genSampleCount, setGenSampleCount] = useState("20");

    const {data: openrouters, isLoading: isLoadingOpenRouters} = useGetApiV1OpenRouterSetting();
    const {data: sessionsData, isLoading: isLoadingSessions} = useGetApiV1TelegramSession({
        query: {enabled: open && genSource === PromptSource.TelegramChannel}
    });
    const authorizedSessions = useMemo(
        () => (sessionsData?.items ?? []).filter(
            (s) => s.id && s.isActive && s.status === TelegramSessionStatus.Authorized
        ),
        [sessionsData]
    );

    const {data: promptData, isLoading: isLoadingPrompt} = useGetApiV1PromptSettingId(
        promptId || "",
        {query: {enabled: !!promptId && open}}
    );

    const form = useForm<FormValues>({
        resolver: zodResolver(formSchema),
        defaultValues: {
            scheduleId,
            topic: "",
            text: "",
            photo: "",
            video: ""
        }
    });

    useEffect(() => {
        if (promptData && open) {
            form.reset({
                scheduleId,
                topic: promptData.topic || "",
                text: promptData.textPrompt || "",
                photo: promptData.picturePrompt || "",
                video: promptData.videoPrompt || ""
            });
        } else if (!promptId && open) {
            form.reset({
                scheduleId,
                topic: "",
                text: "",
                photo: "",
                video: ""
            });
        }
    }, [promptData, form, scheduleId, open, promptId]);

    useEffect(() => {
        setNewOpenRouter(openRouterId || undefined);
    }, [openRouterId, open]);

    const invalidateAfterSave = () => {
        queryClient.invalidateQueries({queryKey: getGetApiV1ScheduleQueryKey()});
        if (promptId) {
            queryClient.invalidateQueries({queryKey: getGetApiV1PromptSettingIdQueryKey(promptId)});
        }
    };

    const {mutate: mutatePatch, isPending: isPatchPending} = usePatchApiV1OpenRouterSettingIdScheduleScheduleId({
        mutation: {
            onSuccess: () => {
                invalidateAfterSave();
            },
            onError: (error) => {
                toast.error("Ошибка привязки модели", {description: error.title || "Не удалось привязать модель"});
            }
        }
    });

    const {mutate: promptCreateMutate, isPending: isCreatePending} = usePostApiV1PromptSetting({
        mutation: {
            onSuccess: () => {
                toast.success("Настройки AI сохранены");
                invalidateAfterSave();
                form.reset();
                setOpen(false);
            },
            onError: (error) => {
                toast.error("Ошибка", {description: error.title || "Ошибка сохранения"});
            }
        }
    });

    const {mutate: promptEditMutate, isPending: isEditPending} = usePutApiV1PromptSettingId({
        mutation: {
            onSuccess: () => {
                toast.success("Настройки AI обновлены");
                invalidateAfterSave();
                form.reset();
                setOpen(false);
            },
            onError: (error) => {
                toast.error("Ошибка", {description: error.title || "Ошибка обновления"});
            }
        }
    });

    const {mutate: generatePrompts, isPending: isGenerating} = usePostApiV1PromptSettingGenerate({
        mutation: {
            onSuccess: (data) => {
                form.setValue("topic", data.topic, {shouldDirty: true, shouldValidate: true});
                form.setValue("text", data.textPrompt, {shouldDirty: true, shouldValidate: true});
                form.setValue("photo", data.photoPrompt, {shouldDirty: true, shouldValidate: true});
                form.setValue("video", data.videoPrompt, {shouldDirty: true, shouldValidate: true});
                const analyzedInfo = data.analyzedMessagesCount > 0
                    ? ` (проанализировано постов: ${data.analyzedMessagesCount})`
                    : "";
                toast.success(`Промпты сгенерированы${analyzedInfo}`, {
                    description: "Проверьте поля и нажмите «Сохранить»"
                });
            },
            onError: (error) => {
                toast.error("Ошибка генерации промптов", {
                    description: error.title || "Не удалось сгенерировать промпты"
                });
            }
        }
    });

    function handleGenerate() {
        const parsedSampleCount = Number(genSampleCount);
        const sampleCount = Number.isInteger(parsedSampleCount)
            ? Math.min(50, Math.max(5, parsedSampleCount))
            : 20;
        const currentTopic = form.getValues("topic").trim();

        if (!newOpenRouter) {
            toast.error("Выберите модель OpenRouter");
            return;
        }

        if (genSource === PromptSource.TopicOnly && !currentTopic) {
            toast.error("Заполните поле «Тема и стиль канала»");
            return;
        }

        if (genSource === PromptSource.TelegramChannel) {
            if (!genChannel.trim()) {
                toast.error("Укажите username или ссылку на канал");
                return;
            }
            if (!genSessionId) {
                toast.error("Выберите авторизованную Telegram-сессию");
                return;
            }
        }

        generatePrompts({
            data: {
                scheduleId,
                openRouterSettingId: newOpenRouter,
                source: genSource,
                topic: currentTopic || null,
                channel: genSource === PromptSource.TelegramChannel ? genChannel.trim() : null,
                telegramSessionId: genSource === PromptSource.TelegramChannel ? genSessionId : null,
                sampleCount,
            }
        });
    }

    function onSubmit(value: FormValues) {
        if (newOpenRouter && newOpenRouter !== openRouterId) {
            mutatePatch({id: newOpenRouter, scheduleId: value.scheduleId});
        }

        const topic = value.topic.trim() || null;
        const textPrompt = value.text.trim() || null;
        const photoPrompt = value.photo.trim() || null;
        const videoPrompt = value.video.trim() || null;

        if (promptId) {
            const appData: EditPromptSettingRequest = {
                topic,
                textPrompt,
                photoPrompt,
                videoPrompt,
            };
            promptEditMutate({
                data: appData,
                id: promptId
            });
        } else {
            const appData: CreatePromptSettingRequest = {
                scheduleId: value.scheduleId,
                topic,
                textPrompt,
                photoPrompt,
                videoPrompt,
            };
            promptCreateMutate({data: appData});
        }
    }

    const isLoadingData = isLoadingPrompt || isLoadingOpenRouters;
    const isSaving = isCreatePending || isEditPending || isPatchPending;

    return (
        <Dialog open={open} onOpenChange={setOpen}>
            <DialogTrigger asChild>
                <Button className="gap-2">AI</Button>
            </DialogTrigger>
            <DialogContent className="max-w-2xl max-h-[90vh] overflow-y-auto">
                <DialogHeader>
                    <DialogTitle>Настройки AI и промптов</DialogTitle>
                    <DialogDescription>
                        Задайте модель, тему канала и инструкции для текста, фото и видео. Можно сгенерировать их автоматически
                    </DialogDescription>
                </DialogHeader>

                <Form {...form}>
                    <form onSubmit={form.handleSubmit(onSubmit)} className="space-y-5">
                        <div className="space-y-2">
                            <Label>Модель OpenRouter</Label>
                            <Select
                                value={newOpenRouter}
                                disabled={isLoadingData || isGenerating}
                                onValueChange={(value) => setNewOpenRouter(value)}
                            >
                                <SelectTrigger className="w-full">
                                    <SelectValue placeholder="Выберите модель"/>
                                </SelectTrigger>
                                <SelectContent>
                                    {openrouters?.openRouterSettingResponses?.map((router) => (
                                        <SelectItem key={router.id} value={router.id || ""}>
                                            {router.model}
                                        </SelectItem>
                                    ))}
                                </SelectContent>
                            </Select>
                        </div>

                        <FormField
                            control={form.control}
                            name="topic"
                            render={({field}) => (
                                <FormItem>
                                    <FormLabel>
                                        Тема и стиль канала{" "}
                                        {isLoadingPrompt && (
                                            <span className="text-xs text-muted-foreground">(Загрузка...)</span>
                                        )}
                                    </FormLabel>
                                    <FormControl>
                                        <Textarea
                                            placeholder="Например: ироничный канал про бэкенд-разработку, короткие посты без воды, обращение на «ты»"
                                            className="min-h-[80px] resize-y"
                                            disabled={isLoadingPrompt || isGenerating}
                                            {...field}
                                        />
                                    </FormControl>
                                    <FormMessage/>
                                </FormItem>
                            )}
                        />

                        <Card className="bg-muted/30">
                            <CardHeader className="pb-3">
                                <CardTitle className="text-base flex items-center gap-2">
                                    <Sparkles className="h-4 w-4 text-violet-600"/>
                                    Автогенерация промптов
                                </CardTitle>
                                <CardDescription>
                                    Сформирует инструкции для текста, фото и видео по теме, указанному каналу или постам этого расписания
                                </CardDescription>
                            </CardHeader>
                            <CardContent className="space-y-3">
                                <div className="grid grid-cols-1 sm:grid-cols-2 gap-3">
                                    <div className="space-y-1.5">
                                        <Label>Источник</Label>
                                        <Select
                                            value={genSource}
                                            onValueChange={(value) => setGenSource(value as PromptGenerationSource)}
                                            disabled={isGenerating}
                                        >
                                            <SelectTrigger className="w-full">
                                                <SelectValue/>
                                            </SelectTrigger>
                                            <SelectContent>
                                                <SelectItem value={PromptSource.TopicOnly}>По теме</SelectItem>
                                                <SelectItem value={PromptSource.TelegramChannel}>
                                                    Спарсить стиль канала
                                                </SelectItem>
                                                <SelectItem value={PromptSource.ScheduleMessages}>
                                                    По постам этого расписания
                                                </SelectItem>
                                            </SelectContent>
                                        </Select>
                                    </div>

                                    {genSource !== PromptSource.TopicOnly && (
                                        <div className="space-y-1.5">
                                            <Label htmlFor="prompt-sample-count">Количество постов (5–50)</Label>
                                            <Input
                                                id="prompt-sample-count"
                                                type="number"
                                                min={5}
                                                max={50}
                                                value={genSampleCount}
                                                onChange={(e) => setGenSampleCount(e.target.value)}
                                                disabled={isGenerating}
                                            />
                                        </div>
                                    )}
                                </div>

                                {genSource === PromptSource.TelegramChannel && (
                                    <div className="grid grid-cols-1 sm:grid-cols-2 gap-3">
                                        <div className="space-y-1.5">
                                            <Label htmlFor="prompt-source-channel">Telegram-канал</Label>
                                            <Input
                                                id="prompt-source-channel"
                                                placeholder="@channel или https://t.me/channel"
                                                value={genChannel}
                                                onChange={(e) => setGenChannel(e.target.value)}
                                                disabled={isGenerating}
                                            />
                                        </div>

                                        <div className="space-y-1.5">
                                            <Label>Telegram-сессия</Label>
                                            <Select
                                                value={genSessionId}
                                                onValueChange={setGenSessionId}
                                                disabled={isGenerating || isLoadingSessions}
                                            >
                                                <SelectTrigger className="w-full">
                                                    <SelectValue
                                                        placeholder={isLoadingSessions ? "Загрузка..." : "Выберите сессию"}
                                                    />
                                                </SelectTrigger>
                                                <SelectContent>
                                                    {authorizedSessions.length === 0 ? (
                                                        <SelectItem value="none" disabled>
                                                            Нет авторизованных сессий
                                                        </SelectItem>
                                                    ) : (
                                                        authorizedSessions.map((session) => (
                                                            <SelectItem key={session.id} value={session.id!}>
                                                                {session.name || session.phoneNumber}
                                                            </SelectItem>
                                                        ))
                                                    )}
                                                </SelectContent>
                                            </Select>
                                        </div>
                                    </div>
                                )}

                                <Button
                                    type="button"
                                    variant="secondary"
                                    className="w-full sm:w-auto gap-2"
                                    onClick={handleGenerate}
                                    disabled={isGenerating || isLoadingData}
                                >
                                    {isGenerating ? (
                                        <>
                                            <Loader2 className="h-4 w-4 animate-spin"/>
                                            Генерация промптов...
                                        </>
                                    ) : (
                                        <>
                                            <Sparkles className="h-4 w-4"/>
                                            Сгенерировать промпты
                                        </>
                                    )}
                                </Button>
                            </CardContent>
                        </Card>

                        <fieldset disabled={isLoadingPrompt || isGenerating} className="space-y-4">
                            <FormField
                                control={form.control}
                                name="text"
                                render={({field}) => (
                                    <FormItem>
                                        <FormLabel>Промпт для текстовых постов</FormLabel>
                                        <FormControl>
                                            <Textarea
                                                placeholder="Инструкция для генерации и рерайта обычных текстовых постов"
                                                className="min-h-[96px] resize-y font-mono text-sm"
                                                {...field}
                                            />
                                        </FormControl>
                                        <FormMessage/>
                                    </FormItem>
                                )}
                            />
                            <FormField
                                control={form.control}
                                name="photo"
                                render={({field}) => (
                                    <FormItem>
                                        <FormLabel>Промпт для фото</FormLabel>
                                        <FormControl>
                                            <Textarea
                                                placeholder="Инструкция для коротких подписей (caption) к фотографиям"
                                                className="min-h-[96px] resize-y font-mono text-sm"
                                                {...field}
                                            />
                                        </FormControl>
                                        <FormMessage/>
                                    </FormItem>
                                )}
                            />
                            <FormField
                                control={form.control}
                                name="video"
                                render={({field}) => (
                                    <FormItem>
                                        <FormLabel>Промпт для видео</FormLabel>
                                        <FormControl>
                                            <Textarea
                                                placeholder="Инструкция для подписей (caption) к видео по стоп-кадрам"
                                                className="min-h-[96px] resize-y font-mono text-sm"
                                                {...field}
                                            />
                                        </FormControl>
                                        <FormMessage/>
                                    </FormItem>
                                )}
                            />
                        </fieldset>

                        <DialogFooter className="gap-2 pt-2">
                            <Button
                                type="button"
                                variant="outline"
                                onClick={() => setOpen(false)}
                                disabled={isSaving}
                            >
                                Отмена
                            </Button>
                            <Button type="submit" disabled={isSaving || isLoadingData || isGenerating}>
                                {isSaving ? (
                                    <>
                                        <Loader2 className="mr-2 h-4 w-4 animate-spin"/>
                                        Сохранение...
                                    </>
                                ) : (
                                    <>
                                        <Save className="mr-2 h-4 w-4"/>
                                        Сохранить
                                    </>
                                )}
                            </Button>
                        </DialogFooter>
                    </form>
                </Form>
            </DialogContent>
        </Dialog>
    );
}
